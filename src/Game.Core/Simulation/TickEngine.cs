using Game.Core.Models;
using Game.Core.Rules;
using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Instance-scoped authoritative simulation loop, spatial chunk index, Sacred Arts core cycling engine,
/// Striker effect runner, and active session tracker. Uses <see cref="PeriodicTimer"/> with zero static state.
/// </summary>
public sealed class TickEngine
{
    public const int MinTickRatePerSecond = 1;
    public const int MaxTickRatePerSecond = 60;

    // Sacred Arts core simulation tuning constants
    public const float OverfillMultiplier = 1.25f;       // Core can overfill to 125% of MadraMax
    private const float OverfillDecayPerSecond = 4.0f;   // Excess overfill gently settles back to 100%
    private const float OverfillGrowthRate = 2.2f;       // Permanent MadraMax growth per second while overfilled
    private const float MaxCoreCapacityCap = 500f;       // Safety cap for Build 3 progression
    private const float BaseCycleMadraPerSecond = 14f;   // Base Madra draw in a matching aura pocket
    private const float AmbientBaselineMadraPerSec = 5f; // Slow trace draw on neutral ground
    private const float CoreBaseRegenPerSecond = 1.4f;   // Passive trickle of core-affinity Madra regeneration
    private const float CoreRegenCapacityRatio = 0.008f; // Bigger cores regenerate slightly faster
    private const float FocusMadraCostPerSecond = 18f;   // Madra consumed per second when compressing
    private const float FocusDensityGainPerSecond = 11f; // CoreDensity % gained per second when focusing
    private const float PureShiftPerSecond = 14f;        // Pure -> any aspect shifts faster (~7s in a rich pocket)
    private const float AspectShiftPerSecond = 4.5f;     // Aspected -> compatible non-opposite shifts slowly (~22s)
    private const float AttunementDecayPerSecond = 6f;   // Cycling matching aura purifies stray partial attunement
    private const float HeatCoolPerSecond = 22f;         // Channel cooling rate when idle
    private const float BurnCoolPerSecond = 26f;         // Cooling rate during Madra Burn recovery
    private const float BurnLockoutSeconds = 4.0f;       // Duration of Madra Burn lockout

    // Placeholder default Striker technique constants
    public const float StrikerMadraCost = 18f;
    private const float StrikerHeatCost = 14f;
    private const float StrikerCooldownSeconds = 0.65f;
    private const float StrikerEffectDurationSeconds = 0.45f;

    private readonly object _simLock = new();
    private readonly Dictionary<string, SimulatedPlayer> _players = new(StringComparer.Ordinal);
    private readonly List<ActiveStrikerEffect> _activeEffects = new();
    private readonly SpatialGrid _spatialGrid = new();
    private readonly VitalAuraField _auraField;
    private readonly StageRuleSetRegistry _stageRules;
    private int _tickRatePerSecond;
    private long _currentTick;

    public TickEngine(
        int tickRatePerSecond = 30,
        StageRuleSetRegistry? stageRules = null,
        VitalAuraField? auraField = null)
    {
        ValidateTickRate(tickRatePerSecond);
        _tickRatePerSecond = tickRatePerSecond;
        StartedAt = DateTime.UtcNow;
        _stageRules = stageRules ?? new StageRuleSetRegistry();
        _auraField = auraField ?? new VitalAuraField();
    }

    public int TickRatePerSecond => Volatile.Read(ref _tickRatePerSecond);

    public DateTime StartedAt { get; }

    public long CurrentTick => Interlocked.Read(ref _currentTick);

    public int ActivePlayerCount
    {
        get
        {
            lock (_simLock)
            {
                return _players.Count;
            }
        }
    }

    public double UptimeSeconds => Math.Max(0, (DateTime.UtcNow - StartedAt).TotalSeconds);

    public void SetTickRate(int tickRatePerSecond)
    {
        ValidateTickRate(tickRatePerSecond);
        Volatile.Write(ref _tickRatePerSecond, tickRatePerSecond);
    }

    private static void ValidateTickRate(int tickRatePerSecond)
    {
        if (tickRatePerSecond < MinTickRatePerSecond || tickRatePerSecond > MaxTickRatePerSecond)
        {
            throw new ArgumentOutOfRangeException(
                nameof(tickRatePerSecond),
                tickRatePerSecond,
                $"Tick rate must be between {MinTickRatePerSecond} and {MaxTickRatePerSecond} ticks per second.");
        }
    }

    public long StepOnce()
    {
        var tick = Interlocked.Increment(ref _currentTick);
        var dt = 1f / TickRatePerSecond;
        var now = DateTime.UtcNow;

        lock (_simLock)
        {
            foreach (var player in _players.Values)
            {
                StepMovement(player, dt, now);
                StepSacredArtsCore(player, dt, now);
            }

            StepActiveEffects(dt);
        }

        return tick;
    }

    public async Task RunAsync(
        CancellationToken cancellationToken,
        Func<long, CancellationToken, Task>? onTickCompleted = null)
    {
        var activeRate = TickRatePerSecond;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1.0 / activeRate));

        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                var latestRate = TickRatePerSecond;
                if (latestRate != activeRate)
                {
                    activeRate = latestRate;
                    timer.Period = TimeSpan.FromSeconds(1.0 / activeRate);
                }

                var tick = StepOnce();
                if (onTickCompleted is not null)
                {
                    await onTickCompleted(tick, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Expected during graceful host shutdown.
        }
    }

    public ActiveSession EnterWorld(string connectionId, PlayerCharacter character)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        ArgumentNullException.ThrowIfNull(character);

        var session = new ActiveSession(
            ConnectionId: connectionId,
            CharacterId: character.Id,
            AccountId: character.AccountId,
            CharacterName: character.Name,
            ZoneId: character.ZoneId,
            EnteredAtUtc: DateTime.UtcNow);

        var copy = character.Clone();
        copy.CoreAspect = AuraAspects.Normalize(copy.CoreAspect);
        if (copy.MadraMax < 50f)
        {
            copy.MadraMax = 100f;
        }

        var chunk = ChunkCoord.FromPosition(copy.X, copy.Y);

        lock (_simLock)
        {
            RemoveInternal(connectionId, out _, out _);

            string? duplicateConn = null;
            foreach (var pair in _players)
            {
                if (pair.Value.Character.Id == copy.Id)
                {
                    duplicateConn = pair.Key;
                    break;
                }
            }

            if (duplicateConn is not null)
            {
                RemoveInternal(duplicateConn, out _, out _);
            }

            _players[connectionId] = new SimulatedPlayer(session, copy, chunk);
            _spatialGrid.Add(copy.ZoneId, chunk, connectionId);
        }

        return session;
    }

    public bool SetPlayerInput(string connectionId, MovementInput input)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            return false;
        }

        var sanitized = input.Sanitize();
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return false;
            }

            player.Input = sanitized;
            return true;
        }
    }

    public bool SetCoreAction(string connectionId, CoreAction action)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            return false;
        }

        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return false;
            }

            if (player.BurnSecondsRemaining > 0f && action != CoreAction.None)
            {
                player.ActiveAction = CoreAction.None;
                return false;
            }

            player.ActiveAction = action;
            return true;
        }
    }

    /// <summary>
    /// Fires the character's placeholder default Striker technique forward in their facing direction,
    /// styled by their current <see cref="PlayerCharacter.CoreAspect"/> (Beam / Flame / Blast / Slash).
    /// </summary>
    public bool TryCastStriker(
        string connectionId,
        out StrikerEffectSnapshot? spawnedEffect,
        out string message)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                spawnedEffect = null;
                message = "No active character session.";
                return false;
            }

            if (player.BurnSecondsRemaining > 0f)
            {
                spawnedEffect = null;
                message = "Cannot cast while suffering Madra Burn.";
                return false;
            }

            if (player.StrikerCooldownRemaining > 0f)
            {
                spawnedEffect = null;
                message = "Striker technique is recharging.";
                return false;
            }

            var ch = player.Character;
            if (ch.MadraCurrent < StrikerMadraCost)
            {
                spawnedEffect = null;
                message = $"Not enough Madra (needs {StrikerMadraCost:F0}).";
                return false;
            }

            var trait = AuraAspects.GetTrait(ch.CoreAspect);
            var dirLen = MathF.Sqrt(player.FacingX * player.FacingX + player.FacingY * player.FacingY);
            var dirX = dirLen > 0.0001f ? player.FacingX / dirLen : 0f;
            var dirY = dirLen > 0.0001f ? player.FacingY / dirLen : 1f;

            ch.MadraCurrent = MathF.Max(0f, ch.MadraCurrent - StrikerMadraCost);
            ch.ChannelHeat = MathF.Min(100f, ch.ChannelHeat + StrikerHeatCost);
            ch.LastSeenAt = DateTime.UtcNow;
            player.StrikerCooldownRemaining = StrikerCooldownSeconds;
            player.IsDirtyForPersistence = true;

            if (ch.ChannelHeat >= 100f)
            {
                player.BurnSecondsRemaining = BurnLockoutSeconds;
                player.ActiveAction = CoreAction.None;
            }

            var effect = new ActiveStrikerEffect(
                EffectId: Guid.NewGuid(),
                OwnerCharacterId: ch.Id,
                ZoneId: ch.ZoneId,
                Chunk: player.CurrentChunk,
                Aspect: trait.Name,
                Style: trait.StrikerStyle,
                OriginX: ch.X,
                OriginY: ch.Y,
                DirX: dirX,
                DirY: dirY,
                Range: trait.StrikerRange,
                DurationSeconds: StrikerEffectDurationSeconds);

            _activeEffects.Add(effect);
            spawnedEffect = effect.ToSnapshot();
            message = $"Cast {trait.StrikerLabel} ({trait.Name} {trait.StrikerStyle}).";
            return true;
        }
    }

    public bool TryBreakthrough(string connectionId, out PlayerCharacter? updatedCharacter, out string message)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                updatedCharacter = null;
                message = "No active character session.";
                return false;
            }

            if (!string.Equals(player.Character.Stage, "Foundation", StringComparison.OrdinalIgnoreCase))
            {
                updatedCharacter = null;
                message = $"Breakthrough beyond {player.Character.Stage} is not unlocked yet.";
                return false;
            }

            if (player.Character.CoreDensity < 100f)
            {
                updatedCharacter = null;
                message = $"Core Density must reach 100% before breaking through (currently {player.Character.CoreDensity:F0}%).";
                return false;
            }

            player.Character.Stage = "Copper";
            player.Character.CoreDensity = 0f;
            player.Character.MadraMax = MathF.Min(MaxCoreCapacityCap, player.Character.MadraMax + 30f);
            player.Character.MadraCurrent = player.Character.MadraMax;
            player.Character.ChannelHeat = 0f;
            player.BurnSecondsRemaining = 0f;
            player.ActiveAction = CoreAction.None;
            player.Character.LastSeenAt = DateTime.UtcNow;
            player.IsDirtyForPersistence = true;

            updatedCharacter = player.Character.Clone();
            message = $"{player.Character.Name} broke through to Copper! Copper Sight is now active.";
            return true;
        }
    }

    public bool ApplyAdminCultivationUpdate(
        Guid characterId,
        string? stage,
        string? coreAspect,
        float? coreDensity)
    {
        lock (_simLock)
        {
            foreach (var player in _players.Values)
            {
                if (player.Character.Id != characterId)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(stage))
                {
                    player.Character.Stage = stage.Trim();
                }

                if (!string.IsNullOrWhiteSpace(coreAspect))
                {
                    player.Character.CoreAspect = AuraAspects.Normalize(coreAspect);
                    player.Character.AttunementAspect = null;
                    player.Character.AttunementProgress = 0f;
                }

                if (coreDensity.HasValue)
                {
                    player.Character.CoreDensity = Math.Clamp(coreDensity.Value, 0f, 100f);
                }

                player.IsDirtyForPersistence = true;
                return true;
            }
        }

        return false;
    }

    public bool LeaveWorld(string connectionId, out ActiveSession? removedSession) =>
        LeaveWorld(connectionId, out removedSession, out _);

    public bool LeaveWorld(
        string connectionId,
        out ActiveSession? removedSession,
        out PlayerCharacter? latestCharacter)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            removedSession = null;
            latestCharacter = null;
            return false;
        }

        lock (_simLock)
        {
            return RemoveInternal(connectionId, out removedSession, out latestCharacter);
        }
    }

    public bool TryGetSession(string connectionId, out ActiveSession? session)
    {
        lock (_simLock)
        {
            if (_players.TryGetValue(connectionId, out var player))
            {
                session = player.Session;
                return true;
            }
        }

        session = null;
        return false;
    }

    public bool TryGetCharacterState(string connectionId, out PlayerCharacter? character)
    {
        lock (_simLock)
        {
            if (_players.TryGetValue(connectionId, out var player))
            {
                character = player.Character.Clone();
                return true;
            }
        }

        character = null;
        return false;
    }

    public IReadOnlyList<ActiveSession> RemoveSessionsForCharacter(Guid characterId)
    {
        var removed = new List<ActiveSession>();
        lock (_simLock)
        {
            var matching = _players
                .Where(p => p.Value.Character.Id == characterId)
                .Select(p => p.Key)
                .ToArray();

            foreach (var connId in matching)
            {
                if (RemoveInternal(connId, out var session, out _) && session is not null)
                {
                    removed.Add(session);
                }
            }
        }

        return removed;
    }

    public IReadOnlyList<ActiveSession> RemoveSessionsForAccount(Guid accountId)
    {
        var removed = new List<ActiveSession>();
        lock (_simLock)
        {
            var matching = _players
                .Where(p => p.Value.Character.AccountId == accountId)
                .Select(p => p.Key)
                .ToArray();

            foreach (var connId in matching)
            {
                if (RemoveInternal(connId, out var session, out _) && session is not null)
                {
                    removed.Add(session);
                }
            }
        }

        return removed;
    }

    public IReadOnlyCollection<ActiveSession> GetActiveSessions()
    {
        lock (_simLock)
        {
            return _players.Values.Select(p => p.Session).ToArray();
        }
    }

    public WorldStateSnapshot? BuildWorldSnapshotForConnection(string connectionId)
    {
        var tick = CurrentTick;
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var viewer))
            {
                return null;
            }

            return BuildSnapshotLocked(viewer, tick);
        }
    }

    public IReadOnlyList<(string ConnectionId, WorldStateSnapshot Snapshot)> BuildWorldSnapshotsForAllPlayers()
    {
        var tick = CurrentTick;
        lock (_simLock)
        {
            if (_players.Count == 0)
            {
                return Array.Empty<(string, WorldStateSnapshot)>();
            }

            var results = new List<(string, WorldStateSnapshot)>(_players.Count);
            foreach (var player in _players.Values)
            {
                results.Add((player.Session.ConnectionId, BuildSnapshotLocked(player, tick)));
            }

            return results;
        }
    }

    public IReadOnlyList<PlayerCharacter> DrainDirtyCharacters()
    {
        lock (_simLock)
        {
            var dirty = new List<PlayerCharacter>();
            foreach (var player in _players.Values)
            {
                if (player.IsDirtyForPersistence)
                {
                    dirty.Add(player.Character.Clone());
                    player.IsDirtyForPersistence = false;
                }
            }

            return dirty;
        }
    }

    public ServerStatusSnapshot CreateStatusSnapshot(bool databaseConnected) =>
        new(
            CurrentTick: CurrentTick,
            TickRate: TickRatePerSecond,
            ActivePlayerCount: ActivePlayerCount,
            ServerUptimeSeconds: Math.Round(UptimeSeconds, 1),
            DatabaseConnected: databaseConnected);

    private void StepMovement(SimulatedPlayer player, float dt, DateTime now)
    {
        if (player.Input.IsZero)
        {
            return;
        }

        var ruleSet = _stageRules.Resolve(player.Character.Stage);
        var speedMultiplier = player.ActiveAction == CoreAction.None ? 1f : 0.45f;
        var speed = ruleSet.BaseMoveSpeed * speedMultiplier;

        player.Character.X += player.Input.MoveX * speed * dt;
        player.Character.Y += player.Input.MoveY * speed * dt;
        player.Character.LastSeenAt = now;

        var inputLen = MathF.Sqrt(
            player.Input.MoveX * player.Input.MoveX +
            player.Input.MoveY * player.Input.MoveY);
        if (inputLen > 0.0001f)
        {
            player.FacingX = player.Input.MoveX / inputLen;
            player.FacingY = player.Input.MoveY / inputLen;
        }

        var nextChunk = ChunkCoord.FromPosition(player.Character.X, player.Character.Y);
        if (nextChunk != player.CurrentChunk)
        {
            _spatialGrid.Move(
                player.Character.ZoneId,
                player.CurrentChunk,
                nextChunk,
                player.Session.ConnectionId);
            player.CurrentChunk = nextChunk;
        }

        player.IsDirtyForPersistence = true;
    }

    private void StepSacredArtsCore(SimulatedPlayer player, float dt, DateTime now)
    {
        var ch = player.Character;
        if (player.StrikerCooldownRemaining > 0f)
        {
            player.StrikerCooldownRemaining = MathF.Max(0f, player.StrikerCooldownRemaining - dt);
        }

        var (ambientAspect, ambientDensity) = _auraField.SampleAt(ch.ZoneId, ch.X, ch.Y);
        player.LastAmbientAspect = ambientAspect;
        player.LastAmbientDensity = ambientDensity;

        var isStrongPocket = ambientDensity >= 0.14f;
        var isAspectMatch = string.Equals(ch.CoreAspect, ambientAspect, StringComparison.OrdinalIgnoreCase);
        var isOpposite = isStrongPocket && !isAspectMatch && AuraAspects.AreOpposites(ch.CoreAspect, ambientAspect);
        var isCompatibleShift = isStrongPocket && !isAspectMatch && !isOpposite;

        if (isStrongPocket && isAspectMatch)
        {
            player.AuraResonanceStatus = "Harmonious";
        }
        else if (isOpposite)
        {
            player.AuraResonanceStatus = "Opposed";
        }
        else if (isCompatibleShift)
        {
            player.AuraResonanceStatus = "Attuning";
        }
        else
        {
            player.AuraResonanceStatus = "Neutral";
        }

        // Handle active Madra Burn lockout first.
        if (player.BurnSecondsRemaining > 0f)
        {
            player.BurnSecondsRemaining = MathF.Max(0f, player.BurnSecondsRemaining - dt);
            player.ActiveAction = CoreAction.None;
            ch.ChannelHeat = MathF.Max(0f, ch.ChannelHeat - BurnCoolPerSecond * dt);
            DecayOverfill(ch, dt);
            player.IsDirtyForPersistence = true;
            return;
        }

        // Passive core Madra trickle: the core naturally regenerates its own affinity up to 100% (never overfills).
        if (player.ActiveAction != CoreAction.Focus && ch.MadraCurrent < ch.MadraMax)
        {
            var passiveRegen = (CoreBaseRegenPerSecond + ch.MadraMax * CoreRegenCapacityRatio) * dt;
            ch.MadraCurrent = MathF.Min(ch.MadraMax, ch.MadraCurrent + passiveRegen);
            player.IsDirtyForPersistence = true;
        }

        if (player.ActiveAction == CoreAction.Cycle)
        {
            float madraGainRate;
            float heatGainRate;

            if (isStrongPocket && isAspectMatch)
            {
                // Matching Vital Aura draws rapidly and purifies any partial foreign attunement.
                madraGainRate = BaseCycleMadraPerSecond * (0.75f + ambientDensity * 1.4f);
                heatGainRate = 12f;

                if (ch.AttunementProgress > 0f)
                {
                    ch.AttunementProgress = MathF.Max(0f, ch.AttunementProgress - AttunementDecayPerSecond * dt);
                    if (ch.AttunementProgress <= 0f)
                    {
                        ch.AttunementAspect = null;
                    }
                }
            }
            else if (isOpposite)
            {
                // Opposite aura (e.g., Water into Fire core) is rejected: zero affinity shift & intense heat!
                madraGainRate = 0.5f;
                heatGainRate = 38f;
            }
            else if (isCompatibleShift)
            {
                // Compatible non-matching aura gradually shifts the core's affinity (much faster from Pure).
                var fromPure = string.Equals(ch.CoreAspect, AuraAspects.Pure, StringComparison.OrdinalIgnoreCase);
                madraGainRate = fromPure
                    ? BaseCycleMadraPerSecond * (0.55f + ambientDensity * 0.7f)
                    : BaseCycleMadraPerSecond * (0.35f + ambientDensity * 0.45f);
                heatGainRate = fromPure ? 15f : 22f;

                var shiftBaseRate = fromPure ? PureShiftPerSecond : AspectShiftPerSecond;
                var shiftGain = shiftBaseRate * (0.5f + ambientDensity) * dt;

                if (string.Equals(ch.AttunementAspect, ambientAspect, StringComparison.OrdinalIgnoreCase))
                {
                    ch.AttunementProgress = MathF.Min(100f, ch.AttunementProgress + shiftGain);
                }
                else if (ch.AttunementProgress > 0f)
                {
                    // Switching to a different foreign aspect first clears existing partial attunement.
                    ch.AttunementProgress = MathF.Max(0f, ch.AttunementProgress - shiftGain * 1.5f);
                    if (ch.AttunementProgress <= 0f)
                    {
                        ch.AttunementAspect = ambientAspect;
                    }
                }
                else
                {
                    ch.AttunementAspect = ambientAspect;
                    ch.AttunementProgress = MathF.Min(100f, shiftGain);
                }

                // Complete affinity shift at 100%!
                if (ch.AttunementProgress >= 100f && !string.IsNullOrWhiteSpace(ch.AttunementAspect))
                {
                    ch.CoreAspect = AuraAspects.Normalize(ch.AttunementAspect);
                    ch.AttunementAspect = null;
                    ch.AttunementProgress = 0f;
                    player.AuraResonanceStatus = "Harmonious";
                }
            }
            else
            {
                // Neutral ground: slow ambient draw of core's own affinity.
                madraGainRate = AmbientBaselineMadraPerSec;
                heatGainRate = 10f;
            }

            var isOverfilling = ch.MadraCurrent >= ch.MadraMax;
            if (isOverfilling && !isOpposite)
            {
                madraGainRate *= 0.55f;
                heatGainRate += 14f;
                if (ch.MadraMax < MaxCoreCapacityCap)
                {
                    var growthMultiplier = isStrongPocket && isAspectMatch ? 1.35f : 0.75f;
                    ch.MadraMax = MathF.Min(MaxCoreCapacityCap, ch.MadraMax + OverfillGrowthRate * growthMultiplier * dt);
                }
            }

            var overfillMax = ch.MadraMax * OverfillMultiplier;
            var cap = isOpposite ? ch.MadraMax : overfillMax;
            ch.MadraCurrent = MathF.Min(cap, ch.MadraCurrent + madraGainRate * dt);
            ch.ChannelHeat = MathF.Min(100f, ch.ChannelHeat + heatGainRate * dt);
            ch.LastSeenAt = now;
            player.IsDirtyForPersistence = true;
        }
        else if (player.ActiveAction == CoreAction.Focus)
        {
            if (ch.MadraCurrent > 0.5f && ch.CoreDensity < 100f)
            {
                var madraSpent = MathF.Min(ch.MadraCurrent, FocusMadraCostPerSecond * dt);
                var spendRatio = madraSpent / (FocusMadraCostPerSecond * dt);
                var pressureBonus = ch.MadraCurrent >= ch.MadraMax ? 1.3f : 1.0f;

                ch.MadraCurrent = MathF.Max(0f, ch.MadraCurrent - madraSpent);
                ch.CoreDensity = MathF.Min(100f, ch.CoreDensity + FocusDensityGainPerSecond * spendRatio * pressureBonus * dt);
                ch.ChannelHeat = MathF.Min(100f, ch.ChannelHeat + 16f * dt);
                ch.LastSeenAt = now;
                player.IsDirtyForPersistence = true;
            }
            else if (ch.ChannelHeat > 0f)
            {
                ch.ChannelHeat = MathF.Max(0f, ch.ChannelHeat - HeatCoolPerSecond * dt);
                player.IsDirtyForPersistence = true;
            }
        }
        else
        {
            var changed = false;
            if (ch.ChannelHeat > 0f)
            {
                ch.ChannelHeat = MathF.Max(0f, ch.ChannelHeat - HeatCoolPerSecond * dt);
                changed = true;
            }

            if (DecayOverfill(ch, dt))
            {
                changed = true;
            }

            if (changed)
            {
                player.IsDirtyForPersistence = true;
            }
        }

        if (ch.ChannelHeat >= 100f)
        {
            player.BurnSecondsRemaining = BurnLockoutSeconds;
            player.ActiveAction = CoreAction.None;
            player.IsDirtyForPersistence = true;
        }
    }

    private void StepActiveEffects(float dt)
    {
        for (var i = _activeEffects.Count - 1; i >= 0; i--)
        {
            var effect = _activeEffects[i];
            effect.AgeSeconds += dt;
            if (effect.AgeSeconds >= effect.DurationSeconds)
            {
                _activeEffects.RemoveAt(i);
            }
        }
    }

    private static bool DecayOverfill(PlayerCharacter ch, float dt)
    {
        if (ch.MadraCurrent <= ch.MadraMax)
        {
            return false;
        }

        ch.MadraCurrent = MathF.Max(ch.MadraMax, ch.MadraCurrent - OverfillDecayPerSecond * dt);
        return true;
    }

    private WorldStateSnapshot BuildSnapshotLocked(SimulatedPlayer viewer, long tick)
    {
        var ruleSet = _stageRules.Resolve(viewer.Character.Stage);
        var nearbyConnections = _spatialGrid.GetNearbyConnections(
            viewer.Character.ZoneId,
            viewer.CurrentChunk,
            ruleSet.PerceptionChunkRadius);

        var entities = new List<WorldEntitySnapshot>(nearbyConnections.Count);
        foreach (var connId in nearbyConnections)
        {
            if (!_players.TryGetValue(connId, out var other))
            {
                continue;
            }

            entities.Add(new WorldEntitySnapshot(
                CharacterId: other.Character.Id,
                Name: other.Character.Name,
                Stage: other.Character.Stage,
                ZoneId: other.Character.ZoneId,
                X: other.Character.X,
                Y: other.Character.Y,
                FacingX: other.FacingX,
                FacingY: other.FacingY,
                ChunkX: other.CurrentChunk.X,
                ChunkY: other.CurrentChunk.Y,
                ActiveAction: other.ActiveAction.ToString(),
                IsBurned: other.BurnSecondsRemaining > 0f));
        }

        var ch = viewer.Character;
        var trait = AuraAspects.GetTrait(ch.CoreAspect);
        var canBreakthrough =
            string.Equals(ch.Stage, "Foundation", StringComparison.OrdinalIgnoreCase) &&
            ch.CoreDensity >= 100f;
        var canCastStriker =
            viewer.BurnSecondsRemaining <= 0f &&
            viewer.StrikerCooldownRemaining <= 0f &&
            ch.MadraCurrent >= StrikerMadraCost;

        var selfCore = new PlayerCoreSnapshot(
            CoreAspect: ch.CoreAspect,
            AttunementAspect: ch.AttunementAspect,
            AttunementProgress: MathF.Round(ch.AttunementProgress, 1),
            MadraCurrent: MathF.Round(ch.MadraCurrent, 1),
            MadraMax: MathF.Round(ch.MadraMax, 1),
            OverfillMax: MathF.Round(ch.MadraMax * OverfillMultiplier, 1),
            CoreDensity: MathF.Round(ch.CoreDensity, 1),
            ChannelHeat: MathF.Round(ch.ChannelHeat, 1),
            IsBurned: viewer.BurnSecondsRemaining > 0f,
            CanBreakthrough: canBreakthrough,
            CanCastStriker: canCastStriker,
            StrikerLabel: trait.StrikerLabel,
            ActiveAction: viewer.ActiveAction.ToString(),
            AuraResonanceStatus: viewer.AuraResonanceStatus,
            PerceivedAmbientAspect: viewer.LastAmbientAspect,
            PerceivedAmbientDensity: MathF.Round(viewer.LastAmbientDensity, 2));

        IReadOnlyList<VitalAuraCell>? auraCells = ruleSet.CanPerceiveVitalAura
            ? _auraField.SampleNeighborhood(ch.ZoneId, viewer.CurrentChunk, ruleSet.PerceptionChunkRadius)
            : null;

        List<StrikerEffectSnapshot>? visibleEffects = null;
        foreach (var effect in _activeEffects)
        {
            if (string.Equals(effect.ZoneId, ch.ZoneId, StringComparison.Ordinal) &&
                effect.Chunk.IsWithinNeighborhood(viewer.CurrentChunk, ruleSet.PerceptionChunkRadius))
            {
                visibleEffects ??= new List<StrikerEffectSnapshot>();
                visibleEffects.Add(effect.ToSnapshot());
            }
        }

        var raw = new WorldStateSnapshot(
            ServerTick: tick,
            ZoneId: ch.ZoneId,
            SelfCharacterId: ch.Id,
            ChunkX: viewer.CurrentChunk.X,
            ChunkY: viewer.CurrentChunk.Y,
            Entities: entities,
            SelfCore: selfCore,
            AuraCells: auraCells,
            ActiveEffects: visibleEffects);

        return ruleSet.FilterSnapshot(raw);
    }

    private bool RemoveInternal(
        string connectionId,
        out ActiveSession? removedSession,
        out PlayerCharacter? latestCharacter)
    {
        if (!_players.Remove(connectionId, out var player))
        {
            removedSession = null;
            latestCharacter = null;
            return false;
        }

        _spatialGrid.Remove(player.Character.ZoneId, player.CurrentChunk, connectionId);
        removedSession = player.Session;
        latestCharacter = player.Character.Clone();
        return true;
    }

    private sealed class SimulatedPlayer
    {
        public SimulatedPlayer(ActiveSession session, PlayerCharacter character, ChunkCoord initialChunk)
        {
            Session = session;
            Character = character;
            CurrentChunk = initialChunk;
        }

        public ActiveSession Session { get; }

        public PlayerCharacter Character { get; }

        public ChunkCoord CurrentChunk { get; set; }

        public MovementInput Input { get; set; } = MovementInput.Zero;

        public CoreAction ActiveAction { get; set; } = CoreAction.None;

        public float BurnSecondsRemaining { get; set; }

        public float StrikerCooldownRemaining { get; set; }

        public string AuraResonanceStatus { get; set; } = "Neutral";

        public string LastAmbientAspect { get; set; } = AuraAspects.Pure;

        public float LastAmbientDensity { get; set; }

        public float FacingX { get; set; }

        public float FacingY { get; set; } = 1f;

        public bool IsDirtyForPersistence { get; set; }
    }

    private sealed class ActiveStrikerEffect
    {
        public ActiveStrikerEffect(
            Guid EffectId,
            Guid OwnerCharacterId,
            string ZoneId,
            ChunkCoord Chunk,
            string Aspect,
            string Style,
            float OriginX,
            float OriginY,
            float DirX,
            float DirY,
            float Range,
            float DurationSeconds)
        {
            this.EffectId = EffectId;
            this.OwnerCharacterId = OwnerCharacterId;
            this.ZoneId = ZoneId;
            this.Chunk = Chunk;
            this.Aspect = Aspect;
            this.Style = Style;
            this.OriginX = OriginX;
            this.OriginY = OriginY;
            this.DirX = DirX;
            this.DirY = DirY;
            this.Range = Range;
            this.DurationSeconds = DurationSeconds;
        }

        public Guid EffectId { get; }
        public Guid OwnerCharacterId { get; }
        public string ZoneId { get; }
        public ChunkCoord Chunk { get; }
        public string Aspect { get; }
        public string Style { get; }
        public float OriginX { get; }
        public float OriginY { get; }
        public float DirX { get; }
        public float DirY { get; }
        public float Range { get; }
        public float DurationSeconds { get; }
        public float AgeSeconds { get; set; }

        public StrikerEffectSnapshot ToSnapshot() =>
            new(
                EffectId: EffectId,
                OwnerCharacterId: OwnerCharacterId,
                Aspect: Aspect,
                Style: Style,
                OriginX: OriginX,
                OriginY: OriginY,
                DirX: DirX,
                DirY: DirY,
                Range: Range,
                Progress: Math.Clamp(AgeSeconds / DurationSeconds, 0f, 1f));
    }
}
