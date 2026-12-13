using Game.Core.Exceptions;
using Game.Core.Models;
using Game.Core.Repositories;
using Game.Core.Simulation;
using Game.Persistence.WriteBehind;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Game.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IPlayerRepository"/> combining synchronous character
/// creation with memory-first write-behind flushing for in-world state updates.
/// </summary>
public sealed class PlayerRepository : IPlayerRepository
{
    private readonly IDbContextFactory<GameDbContext> _dbContextFactory;
    private readonly CharacterWriteBehindBuffer _writeBehindBuffer;

    public PlayerRepository(
        IDbContextFactory<GameDbContext> dbContextFactory,
        CharacterWriteBehindBuffer writeBehindBuffer)
    {
        _dbContextFactory = dbContextFactory;
        _writeBehindBuffer = writeBehindBuffer;
    }

    public async Task<IReadOnlyList<PlayerCharacter>> GetByAccountIdAsync(Guid accountId, CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var rows = await db.Characters
            .AsNoTracking()
            .Include(c => c.Cores)
            .Include(c => c.Techniques)
            .Include(c => c.Skills)
            .Where(c => c.AccountId == accountId)
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        foreach (var row in rows)
        {
            row.Cores = row.Cores.OrderBy(c => c.CoreIndex).ToList();
            row.Techniques = row.Techniques.OrderBy(t => t.SlotIndex).ToList();
            row.Skills ??= [];
            Game.Core.Simulation.SkillCatalog.EnsurePlayerSkills(row);
            row.EnsureActiveCore();
        }

        return rows.Select(_writeBehindBuffer.CacheFromDatabase).ToList();
    }

    public async Task<PlayerCharacter?> GetByIdAsync(Guid characterId, CancellationToken ct = default)
    {
        if (_writeBehindBuffer.TryGetCached(characterId, out var cached) && cached is not null)
        {
            return cached;
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var entity = await db.Characters
            .AsNoTracking()
            .Include(c => c.Cores)
            .Include(c => c.Techniques)
            .Include(c => c.Skills)
            .FirstOrDefaultAsync(c => c.Id == characterId, ct)
            .ConfigureAwait(false);

        if (entity is null)
        {
            return null;
        }

        entity.Cores = entity.Cores.OrderBy(c => c.CoreIndex).ToList();
        entity.Techniques = entity.Techniques.OrderBy(t => t.SlotIndex).ToList();
        entity.Skills ??= [];
        Game.Core.Simulation.SkillCatalog.EnsurePlayerSkills(entity);
        entity.EnsureActiveCore();
        return _writeBehindBuffer.CacheFromDatabase(entity);
    }

    public async Task<PlayerCharacter?> GetByNameAsync(string name, CancellationToken ct = default)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return null;
        }

        var normalized = trimmed.ToLowerInvariant();
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var entity = await db.Characters
            .AsNoTracking()
            .Include(c => c.Cores)
            .Include(c => c.Techniques)
            .Include(c => c.Skills)
            .FirstOrDefaultAsync(c => c.Name.ToLower() == normalized, ct)
            .ConfigureAwait(false);

        if (entity is null)
        {
            return null;
        }

        entity.Cores = entity.Cores.OrderBy(c => c.CoreIndex).ToList();
        entity.Techniques = entity.Techniques.OrderBy(t => t.SlotIndex).ToList();
        entity.Skills ??= [];
        Game.Core.Simulation.SkillCatalog.EnsurePlayerSkills(entity);
        entity.EnsureActiveCore();
        return _writeBehindBuffer.CacheFromDatabase(entity);
    }

    public async Task<PlayerCharacter> CreateCharacterAsync(
        Guid accountId,
        string name,
        string startingZoneId = "StartingValley_Center",
        string? clanId = null,
        string? schoolId = null,
        CancellationToken ct = default)
    {
        var trimmedName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            throw new ArgumentException("Character name is required.", nameof(name));
        }

        // One primary faction: school enrollment clears clan to clanless.
        if (!AffiliationCatalog.TryNormalizeSchoolId(schoolId, out var normalizedSchoolId))
        {
            throw new ArgumentException($"Unknown school id '{schoolId}'.", nameof(schoolId));
        }

        string normalizedClanId;
        if (normalizedSchoolId is not null)
        {
            // Admin seeding a school as primary — clan forced clanless.
            normalizedClanId = AffiliationCatalog.Ids.Clanless;
        }
        else
        {
            // Player create: Wei/Li/Kazan (Wei-weighted roll when blank/clanless).
            normalizedClanId = AffiliationCatalog.ResolveStartingClanId(clanId)
                ?? throw new ArgumentException(
                    $"Starting clan must be wei, li, or kazan (got '{clanId}').",
                    nameof(clanId));
        }

        var pathGoalJson = AffiliationCatalog.BuildPathGoalJson(normalizedClanId, normalizedSchoolId);
        var homeZoneId = SacredValleyZoneCatalog.ResolveHomeZoneId(normalizedClanId, normalizedSchoolId);
        if (!string.IsNullOrWhiteSpace(startingZoneId) &&
            string.Equals(normalizedClanId, AffiliationCatalog.Ids.Clanless, StringComparison.OrdinalIgnoreCase) &&
            normalizedSchoolId is null)
        {
            homeZoneId = startingZoneId.Trim();
        }

        // Starting clan already has standing so early join/return gates aren't hostile.
        var startingRepFaction = normalizedSchoolId ?? normalizedClanId;
        var startingRepJson = "{}";
        if (!string.Equals(startingRepFaction, AffiliationCatalog.Ids.Clanless, StringComparison.OrdinalIgnoreCase))
        {
            startingRepJson = FactionReputationRules.Serialize(
                new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                {
                    [startingRepFaction] = FactionReputationRules.JoinReputationThreshold
                });
        }

        var normalized = trimmedName.ToLowerInvariant();
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);

        if (await db.Characters.AnyAsync(c => c.Name.ToLower() == normalized, ct).ConfigureAwait(false))
        {
            throw new DuplicateNameException("character", trimmedName);
        }

        var now = DateTime.UtcNow;
        var characterId = Guid.NewGuid();
        var primaryCoreId = Guid.NewGuid();
        var primaryCore = new PlayerCore
        {
            Id = primaryCoreId,
            CharacterId = characterId,
            CoreIndex = 0,
            Name = "Primary Core",
            AspectCompositionJson = CoreAspectMix.SingleAspectJson(AuraAspects.Pure),
            TargetAspectRatioJson = pathGoalJson,
            ActiveCyclingTechnique = CyclingTechniques.Balanced,
            MadraCurrent = 50f,
            MadraMax = 100f,
            CoreDensity = 0f,
            CoreSwingThreshold = 0.50f,
            OverchargeLimitRatio = 1.25f,
            UnderchargeLimitRatio = 0.25f,
            MadraRegenRate = 0.18f,
            CycleEfficiencyMultiplier = 1.0f,
            FocusEfficiencyMultiplier = 1.0f,
            CoreGrowthMultiplier = 1.0f,
            OverchargeFatigue = 0f,
            UnderchargeFatigue = 0f,
            CreatedAt = now
        };

        var character = new PlayerCharacter
        {
            Id = characterId,
            AccountId = accountId,
            Name = trimmedName,
            Stage = "Foundation",
            ZoneId = homeZoneId,
            X = 0f,
            Y = 0f,
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 50f,
            MadraMax = 100f,
            CoreDensity = 0f,
            ChannelHeat = 0f,
            ResonanceSeed = Random.Shared.Next(1, int.MaxValue),
            ClanId = normalizedClanId,
            SchoolId = normalizedSchoolId,
            FactionReputationJson = startingRepJson,
            UnlockedTeachIdsJson = "[]",
            CoreSwingThreshold = 0.50f,
            OverchargeLimitRatio = 1.25f,
            UnderchargeLimitRatio = 0.25f,
            MadraRegenRate = 0.18f,
            CycleEfficiencyMultiplier = 1.0f,
            FocusEfficiencyMultiplier = 1.0f,
            ChannelStrainMultiplier = 1.0f,
            ChannelRecoveryRate = 3.5f,
            CoreGrowthMultiplier = 1.0f,
            OverchargeFatigue = 0f,
            UnderchargeFatigue = 0f,
            ActiveCoreId = primaryCoreId,
            CoreSplitRetentionRatio = 0.40f,
            CoreSwitchStrainCost = 14.0f,
            Cores = [primaryCore],
            Version = 1,
            CreatedAt = now,
            LastSeenAt = now
        };
        SkillCatalog.EnsurePlayerSkills(character);

        db.Characters.Add(character);

        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            throw new DuplicateNameException("character", trimmedName);
        }

        return _writeBehindBuffer.CacheFromDatabase(character);
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627);

    public void MarkStateUpdated(PlayerCharacter character)
    {
        _writeBehindBuffer.EnqueueUpdate(character);
    }

    public Task FlushCharacterAsync(Guid characterId, CancellationToken ct = default) =>
        _writeBehindBuffer.FlushCharacterAsync(characterId, ct);

    public Task FlushAllAsync(CancellationToken ct = default) =>
        _writeBehindBuffer.FlushAllAsync(ct);

    public async Task<bool> DeleteCharacterAsync(Guid characterId, CancellationToken ct = default)
    {
        // Evict from memory cache & dirty queue first so the background flush worker cannot race with DELETE.
        _writeBehindBuffer.RemoveCharacter(characterId);

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var character = await db.Characters
            .FirstOrDefaultAsync(c => c.Id == characterId, ct)
            .ConfigureAwait(false);

        if (character is null)
        {
            return false;
        }

        db.Characters.Remove(character);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return true;
    }
}
