using System.Threading.Channels;
using Game.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Game.Persistence.WriteBehind;

/// <summary>
/// Memory-first character cache paired with a <see cref="Channel{T}"/> write-behind queue.
/// Coalesces frequent in-world updates per character and flushes them in batches using EF Core
/// optimistic concurrency on <see cref="PlayerCharacter.Version"/>.
/// </summary>
public sealed class CharacterWriteBehindBuffer
{
    private readonly IDbContextFactory<GameDbContext> _dbContextFactory;
    private readonly ILogger<CharacterWriteBehindBuffer> _logger;

    // Protects in-memory cache and dirty tracking maps (never held during SQL I/O).
    private readonly object _stateLock = new();
    private readonly Dictionary<Guid, PlayerCharacter> _cache = new();
    private readonly Dictionary<Guid, int> _persistedVersions = new();
    private readonly Dictionary<Guid, CharacterStateSnapshot> _dirtySnapshots = new();

    // Serializes database flushes across background worker, disconnect hooks, and shutdown.
    private readonly SemaphoreSlim _flushLock = new(1, 1);

    private readonly Channel<CharacterStateSnapshot> _channel = Channel.CreateUnbounded<CharacterStateSnapshot>(
        new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

    public CharacterWriteBehindBuffer(
        IDbContextFactory<GameDbContext> dbContextFactory,
        ILogger<CharacterWriteBehindBuffer> logger)
    {
        _dbContextFactory = dbContextFactory;
        _logger = logger;
    }

    public ChannelReader<CharacterStateSnapshot> Reader => _channel.Reader;

    public int PendingDirtyCount
    {
        get
        {
            lock (_stateLock)
            {
                return _dirtySnapshots.Count;
            }
        }
    }

    /// <summary>
    /// Seeds or refreshes the in-memory cache from a freshly persisted or loaded SQL entity
    /// without overwriting pending dirty in-memory state.
    /// </summary>
    public PlayerCharacter CacheFromDatabase(PlayerCharacter fromDatabase)
    {
        lock (_stateLock)
        {
            if (_dirtySnapshots.ContainsKey(fromDatabase.Id) && _cache.TryGetValue(fromDatabase.Id, out var dirtyCached))
            {
                return dirtyCached.Clone();
            }

            var clone = fromDatabase.Clone();
            _cache[clone.Id] = clone;
            _persistedVersions[clone.Id] = clone.Version;
            return clone.Clone();
        }
    }

    public bool TryGetCached(Guid characterId, out PlayerCharacter? character)
    {
        lock (_stateLock)
        {
            if (_cache.TryGetValue(characterId, out var cached))
            {
                character = cached.Clone();
                return true;
            }
        }

        character = null;
        return false;
    }

    /// <summary>
    /// Applies an in-world state mutation to the memory cache, increments <see cref="PlayerCharacter.Version"/>,
    /// and pushes an immutable snapshot onto the write-behind channel.
    /// </summary>
    public CharacterStateSnapshot EnqueueUpdate(PlayerCharacter updated)
    {
        ArgumentNullException.ThrowIfNull(updated);

        CharacterStateSnapshot snapshot;
        lock (_stateLock)
        {
            var currentVersion = _cache.TryGetValue(updated.Id, out var existing)
                ? existing.Version
                : updated.Version;

            if (!_persistedVersions.ContainsKey(updated.Id))
            {
                _persistedVersions[updated.Id] = currentVersion;
            }

            var nextVersion = currentVersion + 1;
            var cachedCopy = updated.Clone();
            cachedCopy.EnsureActiveCore();
            cachedCopy.SyncMirrorsFromActiveCore();
            cachedCopy.Version = nextVersion;

            _cache[cachedCopy.Id] = cachedCopy;
            updated.Version = nextVersion;

            snapshot = new CharacterStateSnapshot(
                CharacterId: cachedCopy.Id,
                Stage: cachedCopy.Stage,
                ZoneId: cachedCopy.ZoneId,
                X: cachedCopy.X,
                Y: cachedCopy.Y,
                Z: cachedCopy.Z,
                Health: cachedCopy.Health,
                MaxHealth: cachedCopy.MaxHealth,
                Hunger: cachedCopy.Hunger,
                MaxHunger: cachedCopy.MaxHunger,
                Thirst: cachedCopy.Thirst,
                MaxThirst: cachedCopy.MaxThirst,
                CoreAspect: cachedCopy.CoreAspect,
                AttunementAspect: cachedCopy.AttunementAspect,
                AttunementProgress: cachedCopy.AttunementProgress,
                MadraCurrent: cachedCopy.MadraCurrent,
                MadraMax: cachedCopy.MadraMax,
                CoreDensity: cachedCopy.CoreDensity,
                ChannelHeat: cachedCopy.ChannelHeat,
                CoreSwingThreshold: cachedCopy.CoreSwingThreshold,
                OverchargeLimitRatio: cachedCopy.OverchargeLimitRatio,
                UnderchargeLimitRatio: cachedCopy.UnderchargeLimitRatio,
                MadraRegenRate: cachedCopy.MadraRegenRate,
                CycleEfficiencyMultiplier: cachedCopy.CycleEfficiencyMultiplier,
                FocusEfficiencyMultiplier: cachedCopy.FocusEfficiencyMultiplier,
                ChannelStrainMultiplier: cachedCopy.ChannelStrainMultiplier,
                ChannelRecoveryRate: cachedCopy.ChannelRecoveryRate,
                CoreGrowthMultiplier: cachedCopy.CoreGrowthMultiplier,
                OverchargeFatigue: cachedCopy.OverchargeFatigue,
                UnderchargeFatigue: cachedCopy.UnderchargeFatigue,
                ActiveCoreId: cachedCopy.ActiveCoreId,
                CoreSplitRetentionRatio: cachedCopy.CoreSplitRetentionRatio,
                CoreSwitchStrainCost: cachedCopy.CoreSwitchStrainCost,
                Cores: cachedCopy.Cores.Select(c => c.Clone()).ToArray(),
                Techniques: cachedCopy.Techniques.Select(t => t.Clone()).ToArray(),
                Skills: cachedCopy.Skills.Select(s => s.Clone()).ToArray(),
                ClanId: string.IsNullOrWhiteSpace(cachedCopy.ClanId) ? "clanless" : cachedCopy.ClanId,
                SchoolId: cachedCopy.SchoolId,
                DiscoveredRecipesJson: cachedCopy.DiscoveredRecipesJson ?? "[]",
                DiscoveredTechniqueIdsJson: cachedCopy.DiscoveredTechniqueIdsJson ?? "[]",
                DiscoveredRuneIdsJson: cachedCopy.DiscoveredRuneIdsJson ?? "[]",
                DiscoveredCyclingIdsJson: cachedCopy.DiscoveredCyclingIdsJson ?? "[]",
                QuestProgressJson: cachedCopy.QuestProgressJson ?? "[]",
                FactionReputationJson: cachedCopy.FactionReputationJson ?? "{}",
                UnlockedTeachIdsJson: cachedCopy.UnlockedTeachIdsJson ?? "[]",
                LastSeenAt: cachedCopy.LastSeenAt,
                NextVersion: nextVersion);

            _dirtySnapshots[cachedCopy.Id] = snapshot;
        }

        _channel.Writer.TryWrite(snapshot);
        return snapshot;
    }

    public Task FlushCharacterAsync(Guid characterId, CancellationToken ct = default) =>
        FlushCharacterIdsAsync([characterId], ct);

    /// <summary>
    /// Evicts a deleted character from the in-memory cache and pending dirty map so it is never flushed later.
    /// </summary>
    public void RemoveCharacter(Guid characterId)
    {
        lock (_stateLock)
        {
            _cache.Remove(characterId);
            _dirtySnapshots.Remove(characterId);
            _persistedVersions.Remove(characterId);
        }
    }

    /// <summary>
    /// Evicts multiple deleted characters (e.g., when their parent account is deleted).
    /// </summary>
    public void RemoveCharacters(IEnumerable<Guid> characterIds)
    {
        lock (_stateLock)
        {
            foreach (var id in characterIds)
            {
                _cache.Remove(id);
                _dirtySnapshots.Remove(id);
                _persistedVersions.Remove(id);
            }
        }
    }

    public async Task FlushAllAsync(CancellationToken ct = default)
    {
        Guid[] dirtyIds;
        lock (_stateLock)
        {
            dirtyIds = _dirtySnapshots.Keys.ToArray();
        }

        if (dirtyIds.Length == 0)
        {
            return;
        }

        await FlushCharacterIdsAsync(dirtyIds, ct).ConfigureAwait(false);
    }

    internal async Task FlushCharacterIdsAsync(IReadOnlyCollection<Guid> characterIds, CancellationToken ct = default)
    {
        if (characterIds.Count == 0)
        {
            return;
        }

        await _flushLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var batch = new List<(CharacterStateSnapshot Snapshot, int ExpectedDbVersion)>();

            lock (_stateLock)
            {
                foreach (var id in characterIds)
                {
                    if (_dirtySnapshots.TryGetValue(id, out var snapshot))
                    {
                        var expectedDbVersion = _persistedVersions.TryGetValue(id, out var v) ? v : 1;
                        batch.Add((snapshot, expectedDbVersion));
                    }
                }
            }

            if (batch.Count == 0)
            {
                return;
            }

            var targetIds = batch.Select(item => item.Snapshot.CharacterId).ToArray();

            await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            var entities = await db.Characters
                .Include(c => c.Cores)
                .Include(c => c.Techniques)
                .Include(c => c.Skills)
                .Where(c => targetIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, ct)
                .ConfigureAwait(false);

            var flushedSnapshots = new List<CharacterStateSnapshot>(batch.Count);

            foreach (var (snapshot, expectedDbVersion) in batch)
            {
                if (!entities.TryGetValue(snapshot.CharacterId, out var entity))
                {
                    _logger.LogWarning(
                        "Skipping write-behind flush for missing character {CharacterId}.",
                        snapshot.CharacterId);
                    continue;
                }

                // Anchor the concurrency token to the last version this buffer knows was committed.
                db.Entry(entity).Property(e => e.Version).OriginalValue = expectedDbVersion;

                entity.Stage = snapshot.Stage;
                entity.ZoneId = snapshot.ZoneId;
                entity.X = snapshot.X;
                entity.Y = snapshot.Y;
                entity.Z = snapshot.Z;
                entity.Health = snapshot.Health;
                entity.MaxHealth = snapshot.MaxHealth;
                entity.CoreAspect = snapshot.CoreAspect;
                entity.AttunementAspect = snapshot.AttunementAspect;
                entity.AttunementProgress = snapshot.AttunementProgress;
                entity.MadraCurrent = snapshot.MadraCurrent;
                entity.MadraMax = snapshot.MadraMax;
                entity.CoreDensity = snapshot.CoreDensity;
                entity.ChannelHeat = snapshot.ChannelHeat;
                entity.CoreSwingThreshold = snapshot.CoreSwingThreshold;
                entity.OverchargeLimitRatio = snapshot.OverchargeLimitRatio;
                entity.UnderchargeLimitRatio = snapshot.UnderchargeLimitRatio;
                entity.MadraRegenRate = snapshot.MadraRegenRate;
                entity.CycleEfficiencyMultiplier = snapshot.CycleEfficiencyMultiplier;
                entity.FocusEfficiencyMultiplier = snapshot.FocusEfficiencyMultiplier;
                entity.ChannelStrainMultiplier = snapshot.ChannelStrainMultiplier;
                entity.ChannelRecoveryRate = snapshot.ChannelRecoveryRate;
                entity.CoreGrowthMultiplier = snapshot.CoreGrowthMultiplier;
                entity.OverchargeFatigue = snapshot.OverchargeFatigue;
                entity.UnderchargeFatigue = snapshot.UnderchargeFatigue;
                entity.ActiveCoreId = snapshot.ActiveCoreId;
                entity.CoreSplitRetentionRatio = snapshot.CoreSplitRetentionRatio;
                entity.CoreSwitchStrainCost = snapshot.CoreSwitchStrainCost;
                entity.Hunger = snapshot.Hunger;
                entity.MaxHunger = snapshot.MaxHunger;
                entity.Thirst = snapshot.Thirst;
                entity.MaxThirst = snapshot.MaxThirst;
                entity.ClanId = string.IsNullOrWhiteSpace(snapshot.ClanId) ? "clanless" : snapshot.ClanId;
                entity.SchoolId = snapshot.SchoolId;
                entity.DiscoveredRecipesJson = string.IsNullOrWhiteSpace(snapshot.DiscoveredRecipesJson)
                    ? "[]"
                    : snapshot.DiscoveredRecipesJson;
                entity.DiscoveredTechniqueIdsJson = string.IsNullOrWhiteSpace(snapshot.DiscoveredTechniqueIdsJson)
                    ? "[]"
                    : snapshot.DiscoveredTechniqueIdsJson;
                entity.DiscoveredRuneIdsJson = string.IsNullOrWhiteSpace(snapshot.DiscoveredRuneIdsJson)
                    ? "[]"
                    : snapshot.DiscoveredRuneIdsJson;
                entity.DiscoveredCyclingIdsJson = string.IsNullOrWhiteSpace(snapshot.DiscoveredCyclingIdsJson)
                    ? "[]"
                    : snapshot.DiscoveredCyclingIdsJson;
                entity.QuestProgressJson = string.IsNullOrWhiteSpace(snapshot.QuestProgressJson)
                    ? "[]"
                    : snapshot.QuestProgressJson;
                entity.FactionReputationJson = string.IsNullOrWhiteSpace(snapshot.FactionReputationJson)
                    ? "{}"
                    : snapshot.FactionReputationJson;
                entity.UnlockedTeachIdsJson = string.IsNullOrWhiteSpace(snapshot.UnlockedTeachIdsJson)
                    ? "[]"
                    : snapshot.UnlockedTeachIdsJson;
                entity.LastSeenAt = snapshot.LastSeenAt;
                entity.Version = snapshot.NextVersion;

                // Upsert each PlayerCore row (updating existing cores and inserting newly split cores).
                var existingCoresById = entity.Cores.ToDictionary(c => c.Id);
                foreach (var coreSnap in snapshot.Cores)
                {
                    if (existingCoresById.TryGetValue(coreSnap.Id, out var existingCore))
                    {
                        existingCore.CoreIndex = coreSnap.CoreIndex;
                        existingCore.Name = coreSnap.Name;
                        existingCore.AspectCompositionJson = coreSnap.AspectCompositionJson;
                        existingCore.ActiveCyclingTechnique = coreSnap.ActiveCyclingTechnique;
                        existingCore.TargetPurifyAspect = coreSnap.TargetPurifyAspect;
                        existingCore.TargetAspectRatioJson = coreSnap.TargetAspectRatioJson;
                        existingCore.MadraCurrent = coreSnap.MadraCurrent;
                        existingCore.MadraMax = coreSnap.MadraMax;
                        existingCore.CoreDensity = coreSnap.CoreDensity;
                        existingCore.CoreSwingThreshold = coreSnap.CoreSwingThreshold;
                        existingCore.OverchargeLimitRatio = coreSnap.OverchargeLimitRatio;
                        existingCore.UnderchargeLimitRatio = coreSnap.UnderchargeLimitRatio;
                        existingCore.MadraRegenRate = coreSnap.MadraRegenRate;
                        existingCore.CycleEfficiencyMultiplier = coreSnap.CycleEfficiencyMultiplier;
                        existingCore.FocusEfficiencyMultiplier = coreSnap.FocusEfficiencyMultiplier;
                        existingCore.CoreGrowthMultiplier = coreSnap.CoreGrowthMultiplier;
                        existingCore.OverchargeFatigue = coreSnap.OverchargeFatigue;
                        existingCore.UnderchargeFatigue = coreSnap.UnderchargeFatigue;
                    }
                    else
                    {
                        var addedCore = coreSnap.Clone();
                        addedCore.CharacterId = entity.Id;
                        db.PlayerCores.Add(addedCore);
                    }
                }

                // Upsert & prune PlayerTechnique rows (updating existing, inserting newly bound, deleting unbound).
                var existingTechById = entity.Techniques.ToDictionary(t => t.Id);
                var incomingTechIds = new HashSet<Guid>();
                foreach (var techSnap in snapshot.Techniques)
                {
                    incomingTechIds.Add(techSnap.Id);
                    if (existingTechById.TryGetValue(techSnap.Id, out var existingTech))
                    {
                        existingTech.CoreId = techSnap.CoreId;
                        existingTech.SlotIndex = techSnap.SlotIndex;
                        existingTech.Name = techSnap.Name;
                        existingTech.TechniqueType = techSnap.TechniqueType;
                        existingTech.Aspect = techSnap.Aspect;
                        existingTech.EnforcerTarget = techSnap.EnforcerTarget;
                        existingTech.ForgerShape = techSnap.ForgerShape;
                        existingTech.PathPointsJson = techSnap.PathPointsJson;
                        existingTech.ResonanceScore = techSnap.ResonanceScore;
                        existingTech.BindingMastery = techSnap.BindingMastery;
                        existingTech.MadraCost = techSnap.MadraCost;
                        existingTech.StrainCost = techSnap.StrainCost;
                        existingTech.PowerMultiplier = techSnap.PowerMultiplier;
                    }
                    else
                    {
                        var addedTech = techSnap.Clone();
                        addedTech.CharacterId = entity.Id;
                        db.PlayerTechniques.Add(addedTech);
                    }
                }

                foreach (var removedTech in entity.Techniques.Where(t => !incomingTechIds.Contains(t.Id)).ToList())
                {
                    db.PlayerTechniques.Remove(removedTech);
                }

                // Upsert & prune PlayerSkill rows.
                var existingSkillById = entity.Skills.ToDictionary(s => s.Id);
                var incomingSkillIds = new HashSet<Guid>();
                foreach (var skillSnap in snapshot.Skills)
                {
                    incomingSkillIds.Add(skillSnap.Id);
                    if (existingSkillById.TryGetValue(skillSnap.Id, out var existingSkill))
                    {
                        existingSkill.SkillId = skillSnap.SkillId;
                        existingSkill.Value = skillSnap.Value;
                        existingSkill.Experience = skillSnap.Experience;
                        existingSkill.UpdatedAt = skillSnap.UpdatedAt;
                    }
                    else
                    {
                        var addedSkill = skillSnap.Clone();
                        addedSkill.CharacterId = entity.Id;
                        db.PlayerSkills.Add(addedSkill);
                    }
                }

                foreach (var removedSkill in entity.Skills.Where(s => !incomingSkillIds.Contains(s.Id)).ToList())
                {
                    db.PlayerSkills.Remove(removedSkill);
                }

                flushedSnapshots.Add(snapshot);
            }

            if (flushedSnapshots.Count == 0)
            {
                return;
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);

            lock (_stateLock)
            {
                foreach (var snapshot in flushedSnapshots)
                {
                    _persistedVersions[snapshot.CharacterId] = snapshot.NextVersion;

                    // Only clear the dirty marker if no newer mutation arrived mid-flush.
                    if (_dirtySnapshots.TryGetValue(snapshot.CharacterId, out var latest) &&
                        latest.NextVersion == snapshot.NextVersion)
                    {
                        _dirtySnapshots.Remove(snapshot.CharacterId);
                    }
                }
            }

            _logger.LogDebug("Flushed {Count} dirty character state snapshot(s) to SQL.", flushedSnapshots.Count);
        }
        finally
        {
            _flushLock.Release();
        }
    }
}
