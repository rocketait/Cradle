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

    // Baseline tuning constants (modulated by per-character stats stored on PlayerCharacter)
    private const float OverchargeBaseGrowthPerSecond = 2.6f; // Base MadraMax growth/sec when freshly overcharging
    private const float UnderchargeBaseGrowthPerSecond = 2.0f;// Base MadraMax growth/sec while freshly in negative deficit
    private const float UnderchargeCastGrowthBurst = 1.4f;    // Immediate MadraMax stretch when plunging negative via cast
    private const float OverchargeFatiguePerSecond = 0.24f;   // Slows overcharge growth until core swings below threshold
    private const float UnderchargeFatiguePerSecond = 0.28f;  // Slows deficit growth until core swings above threshold
    private const float UnderchargeCastFatigueBurst = 0.22f;
    private const float MaxCoreCapacityCap = 500f;
    private const float BaseCycleAuraDrawPerSecond = 14f;     // Aura units consumed from the local cell per second
    private const float OpposedAuraDrawPerSecond = 2.5f;      // Minimal rejected draw when cycling opposite aura
    private const float DepletedGroundCycleMadraPerSec = 1.2f;// Bare trace trickle when cycling empty ground
    private const float CoreRegenCapacityRatio = 0.008f;
    private const float FocusMadraCostPerSecond = 18f;
    private const float FocusDensityGainPerSecond = 11f;
    private const float PureShiftPerSecond = 14f;
    private const float AspectShiftPerSecond = 4.5f;
    private const float AttunementDecayPerSecond = 6f;
    private const float BurnLockoutSeconds = 4.0f;

    // Placeholder default Striker technique constants
    public const float StrikerMadraCost = 18f;
    public const float StrikerAuraReleaseAmount = 10f;        // Released Vital Aura (< StrikerMadraCost) on cast
    private const float StrikerBaseStrainCost = 12f;
    private const float StrikerDeficitStrainCost = 48f;       // Negative Madra inflicts far more strain than anything else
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
        SanitizeCharacterStats(copy);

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

            // Cannot Focus/compress when Madra is depleted or negative.
            if (action == CoreAction.Focus && player.Character.MadraCurrent <= 0.05f)
            {
                player.ActiveAction = CoreAction.None;
                return false;
            }

            player.ActiveAction = action;
            return true;
        }
    }

    /// <summary>
    /// Fires the character's placeholder default Striker technique forward in their facing direction.
    /// Allows pushing into negative Madra down to <c>-MadraMax * UnderchargeLimitRatio</c> at heavy
    /// Channel Strain cost while also stretching the core pool (subject to <see cref="PlayerCharacter.UnderchargeFatigue"/>).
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
                message = "Cannot cast while suffering Channel Burn.";
                return false;
            }

            if (player.StrikerCooldownRemaining > 0f)
            {
                spawnedEffect = null;
                message = "Striker technique is recharging.";
                return false;
            }

            var ch = player.Character;
            var negativeFloor = -ch.MadraMax * ch.UnderchargeLimitRatio;
            if (ch.MadraCurrent - StrikerMadraCost < negativeFloor)
            {
                spawnedEffect = null;
                message = "Core is too depleted even for a deficit cast.";
                return false;
            }

            var trait = AuraAspects.GetTrait(ch.CoreAspect);
            var dirLen = MathF.Sqrt(player.FacingX * player.FacingX + player.FacingY * player.FacingY);
            var dirX = dirLen > 0.0001f ? player.FacingX / dirLen : 0f;
            var dirY = dirLen > 0.0001f ? player.FacingY / dirLen : 1f;

            var entersOrDeepensDeficit = ch.MadraCurrent - StrikerMadraCost < 0f;
            var baseStrain = entersOrDeepensDeficit ? StrikerDeficitStrainCost : StrikerBaseStrainCost;

            ch.MadraCurrent = MathF.Max(negativeFloor, ch.MadraCurrent - StrikerMadraCost);
            ch.ChannelHeat = MathF.Min(100f, ch.ChannelHeat + baseStrain * ch.ChannelStrainMultiplier);
            ch.LastSeenAt = DateTime.UtcNow;
            player.StrikerCooldownRemaining = StrikerCooldownSeconds;
            player.IsDirtyForPersistence = true;

            // Dropping below the character's swing threshold resets Overcharge growth fatigue.
            UpdateSwingFatigueResets(ch);

            // Plunging into negative Madra stretches MadraMax (diminished by UnderchargeFatigue).
            if (entersOrDeepensDeficit && ch.MadraMax < MaxCoreCapacityCap)
            {
                var eff = GetFatigueEfficiency(ch.UnderchargeFatigue);
                if (eff > 0.001f)
                {
                    ch.MadraMax = MathF.Min(
                        MaxCoreCapacityCap,
                        ch.MadraMax + UnderchargeCastGrowthBurst * eff * ch.CoreGrowthMultiplier);
                    ch.UnderchargeFatigue = MathF.Min(1f, ch.UnderchargeFatigue + UnderchargeCastFatigueBurst);
                }
            }

            // Stop Focus immediately if Madra dropped to <= 0.
            if (ch.MadraCurrent <= 0f && player.ActiveAction == CoreAction.Focus)
            {
                player.ActiveAction = CoreAction.None;
            }

            if (ch.ChannelHeat >= 100f)
            {
                player.BurnSecondsRemaining = BurnLockoutSeconds;
                player.ActiveAction = CoreAction.None;
            }

            // Release dissipated Madra into the surrounding area as Vital Aura (strictly less than Madra spent).
            var castAuraDensity = CoreDensityScale.ToDensityRating(ch.CoreDensity);
            _auraField.ReleaseAura(ch.ZoneId, ch.X, ch.Y, trait.Name, StrikerAuraReleaseAmount * 0.40f, castAuraDensity);
            _auraField.ReleaseAura(
                ch.ZoneId,
                ch.X + dirX * 3.5f,
                ch.Y + dirY * 3.5f,
                trait.Name,
                StrikerAuraReleaseAmount * 0.60f,
                castAuraDensity);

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

            var (_, stageCeiling) = CoreDensityScale.GetStageRange(player.Character.Stage);
            if (player.Character.CoreDensity < stageCeiling)
            {
                var pct = CoreDensityScale.GetStageProgressPercent(player.Character.Stage, player.Character.CoreDensity);
                updatedCharacter = null;
                message = $"Core Density must reach 100% ({stageCeiling:F0}) before breaking through (currently {pct:F0}%).";
                return false;
            }

            player.Character.Stage = "Copper";
            // Keep CoreDensity continuous across stages (Copper starts at the 100 breakpoint).
            player.Character.CoreDensity = MathF.Max(CoreDensityScale.CopperBreakpoint, player.Character.CoreDensity);
            player.Character.MadraMax = MathF.Min(MaxCoreCapacityCap, player.Character.MadraMax + 30f);
            player.Character.MadraCurrent = player.Character.MadraMax;
            player.Character.ChannelHeat = 0f;
            player.Character.OverchargeFatigue = 0f;
            player.Character.UnderchargeFatigue = 0f;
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
                    if (!coreDensity.HasValue)
                    {
                        player.Character.CoreDensity = CoreDensityScale.AlignToStage(
                            player.Character.Stage,
                            player.Character.CoreDensity);
                    }
                }

                if (!string.IsNullOrWhiteSpace(coreAspect))
                {
                    player.Character.CoreAspect = AuraAspects.Normalize(coreAspect);
                    player.Character.AttunementAspect = null;
                    player.Character.AttunementProgress = 0f;
                }

                if (coreDensity.HasValue)
                {
                    player.Character.CoreDensity = CoreDensityScale.AlignToStage(
                        player.Character.Stage,
                        coreDensity.Value);
                }

                player.IsDirtyForPersistence = true;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Admin tool: spawns or refills a Vital Aura field live inside the authoritative simulation.
    /// </summary>
    public AuraFieldSpawnResult SpawnAdminAuraField(
        string zoneId,
        float x,
        float y,
        string aspect,
        float radius,
        float amountPerCell,
        float density)
    {
        lock (_simLock)
        {
            return _auraField.SpawnField(zoneId, x, y, aspect, radius, amountPerCell, density);
        }
    }

    /// <summary>
    /// Reads the live Vital Aura cell state at (x, y) in a thread-safe manner.
    /// </summary>
    public AuraSample SampleAuraAt(string zoneId, float x, float y)
    {
        lock (_simLock)
        {
            return _auraField.SampleAt(zoneId, x, y);
        }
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
            return _players.Values
                .Select(p => p.Session with
                {
                    X = MathF.Round(p.Character.X, 2),
                    Y = MathF.Round(p.Character.Y, 2)
                })
                .ToArray();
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

        var ambient = _auraField.SampleAt(ch.ZoneId, ch.X, ch.Y);
        player.LastAmbientAspect = ambient.Aspect;
        player.LastAmbientDensity = ambient.Density;
        player.LastAmbientAmount = ambient.Amount;

        var hasUsableAura =
            ambient.Amount > VitalAuraField.MinUsableAmount &&
            ambient.Density >= VitalAuraField.MinVisibleDensity;
        var isAspectMatch = string.Equals(ch.CoreAspect, ambient.Aspect, StringComparison.OrdinalIgnoreCase);
        var isOpposite = hasUsableAura && !isAspectMatch && AuraAspects.AreOpposites(ch.CoreAspect, ambient.Aspect);
        var isCompatibleShift = hasUsableAura && !isAspectMatch && !isOpposite;

        if (!hasUsableAura)
        {
            player.AuraResonanceStatus = "Depleted";
        }
        else if (isAspectMatch)
        {
            player.AuraResonanceStatus = "Harmonious";
        }
        else if (isOpposite)
        {
            player.AuraResonanceStatus = "Opposed";
        }
        else
        {
            player.AuraResonanceStatus = "Attuning";
        }

        // Enforce Focus guard: cannot Focus when Madra is <= 0.
        if (player.ActiveAction == CoreAction.Focus && ch.MadraCurrent <= 0f)
        {
            player.ActiveAction = CoreAction.None;
        }

        // Handle active Channel Burn lockout first (overcharge stays intact—no decay).
        if (player.BurnSecondsRemaining > 0f)
        {
            player.BurnSecondsRemaining = MathF.Max(0f, player.BurnSecondsRemaining - dt);
            player.ActiveAction = CoreAction.None;
            ch.ChannelHeat = MathF.Max(0f, ch.ChannelHeat - ch.ChannelRecoveryRate * 1.15f * dt);
            player.IsDirtyForPersistence = true;
            return;
        }

        // Passive core Madra trickle using character's MadraRegenRate (never overcharges past MadraMax).
        if (player.ActiveAction != CoreAction.Focus && ch.MadraCurrent < ch.MadraMax)
        {
            var passiveRegen = (ch.MadraRegenRate + ch.MadraMax * CoreRegenCapacityRatio) * dt;
            ch.MadraCurrent = MathF.Min(ch.MadraMax, ch.MadraCurrent + passiveRegen);
            player.IsDirtyForPersistence = true;
        }

        // Negative Madra continuously stretches the core slightly (subject to UnderchargeFatigue)
        // while inflicting heavier Channel Strain than anything else if pushed.
        var isNegative = ch.MadraCurrent < 0f;
        if (isNegative && ch.MadraMax < MaxCoreCapacityCap)
        {
            var underEff = GetFatigueEfficiency(ch.UnderchargeFatigue);
            if (underEff > 0.001f)
            {
                ch.MadraMax = MathF.Min(
                    MaxCoreCapacityCap,
                    ch.MadraMax + UnderchargeBaseGrowthPerSecond * underEff * ch.CoreGrowthMultiplier * dt);
                ch.UnderchargeFatigue = MathF.Min(1f, ch.UnderchargeFatigue + UnderchargeFatiguePerSecond * dt);
                player.IsDirtyForPersistence = true;
            }
        }

        if (player.ActiveAction == CoreAction.Cycle)
        {
            var fullnessRatio = ch.MadraMax > 0f ? ch.MadraCurrent / ch.MadraMax : 0f;
            var isOvercharging = ch.MadraCurrent >= ch.MadraMax;

            // Strain curve uses character's CoreSwingThreshold: gentle below threshold, moderate above,
            // steep while overcharging, and severest when pulling out of negative Madra.
            float baseCycleStrain = isNegative
                ? 36f
                : fullnessRatio < ch.CoreSwingThreshold
                    ? 4.5f
                    : isOvercharging
                        ? 26f
                        : 11f;

            float madraGain = 0f;
            float strainGainRate = baseCycleStrain;
            float relativeDensity = 0f;
            float consumedAura = 0f;

            if (hasUsableAura)
            {
                var requestedAura = (isOpposite
                    ? OpposedAuraDrawPerSecond
                    : BaseCycleAuraDrawPerSecond * ch.CycleEfficiencyMultiplier) * dt;

                var drawn = _auraField.ConsumeAt(ch.ZoneId, ch.X, ch.Y, requestedAura);
                consumedAura = drawn.ConsumedAmount;
                player.LastAmbientAmount = drawn.RemainingAmount;
                if (drawn.RemainingAmount <= VitalAuraField.MinUsableAmount)
                {
                    player.LastAmbientDensity = 0f;
                }

                // Compare ambient aura density directly against the character's single continuous CoreDensity rating.
                var charDensityRating = CoreDensityScale.ToDensityRating(ch.CoreDensity);
                relativeDensity = Math.Clamp(drawn.Density / MathF.Max(0.1f, charDensityRating), 0.20f, 3.5f);

                if (isAspectMatch)
                {
                    madraGain = consumedAura * relativeDensity;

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
                    madraGain = consumedAura * 0.15f;
                    strainGainRate = MathF.Max(baseCycleStrain, 38f);
                }
                else if (isCompatibleShift)
                {
                    var fromPure = string.Equals(ch.CoreAspect, AuraAspects.Pure, StringComparison.OrdinalIgnoreCase);
                    madraGain = consumedAura * relativeDensity * (fromPure ? 0.65f : 0.42f);
                    strainGainRate = baseCycleStrain + (fromPure ? 3f : 9f);

                    // Higher continuous CoreDensity resists affinity change (covers both stage and within-stage density).
                    var densityResistance = CoreDensityScale.GetAffinityShiftResistance(ch.CoreDensity);
                    var shiftBaseRate = fromPure ? PureShiftPerSecond : AspectShiftPerSecond;
                    var drawFraction = requestedAura > 0f ? Math.Clamp(consumedAura / requestedAura, 0f, 1f) : 0f;
                    var shiftGain = (shiftBaseRate * (0.5f + MathF.Min(2.5f, drawn.Density)) * drawFraction /
                        densityResistance) * dt;

                    if (string.Equals(ch.AttunementAspect, drawn.Aspect, StringComparison.OrdinalIgnoreCase))
                    {
                        ch.AttunementProgress = MathF.Min(100f, ch.AttunementProgress + shiftGain);
                    }
                    else if (ch.AttunementProgress > 0f)
                    {
                        ch.AttunementProgress = MathF.Max(0f, ch.AttunementProgress - shiftGain * 1.5f);
                        if (ch.AttunementProgress <= 0f)
                        {
                            ch.AttunementAspect = drawn.Aspect;
                        }
                    }
                    else
                    {
                        ch.AttunementAspect = drawn.Aspect;
                        ch.AttunementProgress = MathF.Min(100f, shiftGain);
                    }

                    if (ch.AttunementProgress >= 100f && !string.IsNullOrWhiteSpace(ch.AttunementAspect))
                    {
                        ch.CoreAspect = AuraAspects.Normalize(ch.AttunementAspect);
                        ch.AttunementAspect = null;
                        ch.AttunementProgress = 0f;
                        player.AuraResonanceStatus = "Harmonious";
                    }
                }
            }
            else
            {
                // Dry/depleted area: only trace ambient trickle, never enough to overcharge or shift affinity.
                madraGain = DepletedGroundCycleMadraPerSec * ch.CycleEfficiencyMultiplier * dt;
            }

            // Overcharging expands MadraMax with diminishing returns (OverchargeFatigue) until core swings below threshold.
            if (isOvercharging && !isOpposite && consumedAura > 0f)
            {
                madraGain *= 0.55f;
                if (ch.MadraMax < MaxCoreCapacityCap)
                {
                    var overEff = GetFatigueEfficiency(ch.OverchargeFatigue);
                    if (overEff > 0.001f)
                    {
                        var auraBonus = isAspectMatch ? Math.Clamp(relativeDensity, 0.4f, 2.2f) : 0.65f;
                        ch.MadraMax = MathF.Min(
                            MaxCoreCapacityCap,
                            ch.MadraMax + OverchargeBaseGrowthPerSecond * auraBonus * overEff * ch.CoreGrowthMultiplier * dt);
                        ch.OverchargeFatigue = MathF.Min(1f, ch.OverchargeFatigue + OverchargeFatiguePerSecond * dt);
                    }
                }
            }

            var overfillMax = ch.MadraMax * ch.OverchargeLimitRatio;
            var cap = (isOpposite || !hasUsableAura) ? ch.MadraMax : overfillMax;
            if (ch.MadraCurrent < cap)
            {
                ch.MadraCurrent = MathF.Min(cap, ch.MadraCurrent + madraGain);
            }
            ch.ChannelHeat = MathF.Min(100f, ch.ChannelHeat + strainGainRate * ch.ChannelStrainMultiplier * dt);
            ch.LastSeenAt = now;
            player.IsDirtyForPersistence = true;
        }
        else if (player.ActiveAction == CoreAction.Focus)
        {
            var (_, stageCeiling) = CoreDensityScale.GetStageRange(ch.Stage);

            // Focus requires positive Madra and compresses up to the current stage's density breakpoint.
            if (ch.MadraCurrent > 0.05f && ch.CoreDensity < stageCeiling)
            {
                var madraSpent = MathF.Min(ch.MadraCurrent, FocusMadraCostPerSecond * dt);
                var spendRatio = madraSpent / (FocusMadraCostPerSecond * dt);
                var pressureBonus = ch.MadraCurrent >= ch.MadraMax ? 1.3f : 1.0f;
                var focusStrainRate = ch.MadraCurrent >= ch.MadraMax ? 30f : 24f;

                ch.MadraCurrent = MathF.Max(0f, ch.MadraCurrent - madraSpent);
                ch.CoreDensity = MathF.Min(
                    stageCeiling,
                    ch.CoreDensity + FocusDensityGainPerSecond * spendRatio * pressureBonus * ch.FocusEfficiencyMultiplier * dt);
                ch.ChannelHeat = MathF.Min(100f, ch.ChannelHeat + focusStrainRate * ch.ChannelStrainMultiplier * dt);
                ch.LastSeenAt = now;
                player.IsDirtyForPersistence = true;

                if (ch.MadraCurrent <= 0.05f)
                {
                    player.ActiveAction = CoreAction.None;
                }
            }
            else
            {
                if (ch.MadraCurrent <= 0.05f)
                {
                    player.ActiveAction = CoreAction.None;
                }
                if (ch.ChannelHeat > 0f)
                {
                    ch.ChannelHeat = MathF.Max(0f, ch.ChannelHeat - ch.ChannelRecoveryRate * dt);
                    player.IsDirtyForPersistence = true;
                }
            }
        }
        else
        {
            // Idle: channels recover using character's ChannelRecoveryRate (slower while in negative Madra);
            // overcharge is preserved with zero decay.
            if (ch.ChannelHeat > 0f)
            {
                var recoveryRate = isNegative ? ch.ChannelRecoveryRate * 0.45f : ch.ChannelRecoveryRate;
                ch.ChannelHeat = MathF.Max(0f, ch.ChannelHeat - recoveryRate * dt);
                player.IsDirtyForPersistence = true;
            }
        }

        UpdateSwingFatigueResets(ch);

        if (ch.ChannelHeat >= 100f)
        {
            player.BurnSecondsRemaining = BurnLockoutSeconds;
            player.ActiveAction = CoreAction.None;
            player.IsDirtyForPersistence = true;
        }
    }

    /// <summary>
    /// Resets overcharge growth fatigue once Madra drops below the character's <see cref="PlayerCharacter.CoreSwingThreshold"/>,
    /// and resets undercharge growth fatigue once Madra rises above that same threshold.
    /// </summary>
    private static void UpdateSwingFatigueResets(PlayerCharacter ch)
    {
        var swingPoint = ch.MadraMax * ch.CoreSwingThreshold;
        if (ch.MadraCurrent < swingPoint && ch.OverchargeFatigue > 0f)
        {
            ch.OverchargeFatigue = 0f;
        }

        if (ch.MadraCurrent > swingPoint && ch.UnderchargeFatigue > 0f)
        {
            ch.UnderchargeFatigue = 0f;
        }
    }

    private static float GetFatigueEfficiency(float fatigue)
    {
        var remaining = Math.Clamp(1f - fatigue, 0f, 1f);
        return remaining * remaining;
    }

    private static void SanitizeCharacterStats(PlayerCharacter ch)
    {
        ch.CoreAspect = AuraAspects.Normalize(ch.CoreAspect);
        ch.CoreDensity = CoreDensityScale.AlignToStage(ch.Stage, ch.CoreDensity);
        if (ch.MadraMax < 50f) ch.MadraMax = 100f;
        if (ch.CoreSwingThreshold <= 0.05f || ch.CoreSwingThreshold >= 0.95f) ch.CoreSwingThreshold = 0.50f;
        if (ch.OverchargeLimitRatio <= 1.0f) ch.OverchargeLimitRatio = 1.25f;
        if (ch.UnderchargeLimitRatio <= 0f) ch.UnderchargeLimitRatio = 0.25f;
        if (ch.MadraRegenRate <= 0f) ch.MadraRegenRate = 1.4f;
        if (ch.CycleEfficiencyMultiplier <= 0f) ch.CycleEfficiencyMultiplier = 1.0f;
        if (ch.FocusEfficiencyMultiplier <= 0f) ch.FocusEfficiencyMultiplier = 1.0f;
        if (ch.ChannelStrainMultiplier <= 0f) ch.ChannelStrainMultiplier = 1.0f;
        if (ch.ChannelRecoveryRate <= 0f) ch.ChannelRecoveryRate = 22.0f;
        if (ch.CoreGrowthMultiplier <= 0f) ch.CoreGrowthMultiplier = 1.0f;
        ch.OverchargeFatigue = Math.Clamp(ch.OverchargeFatigue, 0f, 1f);
        ch.UnderchargeFatigue = Math.Clamp(ch.UnderchargeFatigue, 0f, 1f);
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
        var negativeFloor = -ch.MadraMax * ch.UnderchargeLimitRatio;
        var (_, stageCeiling) = CoreDensityScale.GetStageRange(ch.Stage);
        var stageProgressPct = CoreDensityScale.GetStageProgressPercent(ch.Stage, ch.CoreDensity);
        var canBreakthrough =
            string.Equals(ch.Stage, "Foundation", StringComparison.OrdinalIgnoreCase) &&
            ch.CoreDensity >= CoreDensityScale.CopperBreakpoint;
        var canFocus =
            viewer.BurnSecondsRemaining <= 0f &&
            ch.MadraCurrent > 0.05f &&
            ch.CoreDensity < stageCeiling;
        var canCastStriker =
            viewer.BurnSecondsRemaining <= 0f &&
            viewer.StrikerCooldownRemaining <= 0f &&
            ch.MadraCurrent - StrikerMadraCost >= negativeFloor;

        var selfCore = new PlayerCoreSnapshot(
            CoreAspect: ch.CoreAspect,
            AttunementAspect: ch.AttunementAspect,
            AttunementProgress: MathF.Round(ch.AttunementProgress, 1),
            MadraCurrent: MathF.Round(ch.MadraCurrent, 1),
            MadraMax: MathF.Round(ch.MadraMax, 1),
            OverfillMax: MathF.Round(ch.MadraMax * ch.OverchargeLimitRatio, 1),
            NegativeMadraFloor: MathF.Round(negativeFloor, 1),
            CoreSwingThreshold: MathF.Round(ch.CoreSwingThreshold, 2),
            OverchargeGrowthEfficiency: MathF.Round(GetFatigueEfficiency(ch.OverchargeFatigue) * 100f, 0),
            UnderchargeGrowthEfficiency: MathF.Round(GetFatigueEfficiency(ch.UnderchargeFatigue) * 100f, 0),
            CoreDensity: MathF.Round(ch.CoreDensity, 1),
            CoreDensityStagePercent: MathF.Round(stageProgressPct, 1),
            CoreDensityTier: MathF.Round(CoreDensityScale.ToDensityRating(ch.CoreDensity), 2),
            ChannelStrain: MathF.Round(ch.ChannelHeat, 1),
            IsBurned: viewer.BurnSecondsRemaining > 0f,
            CanFocus: canFocus,
            CanBreakthrough: canBreakthrough,
            CanCastStriker: canCastStriker,
            StrikerLabel: trait.StrikerLabel,
            ActiveAction: viewer.ActiveAction.ToString(),
            AuraResonanceStatus: viewer.AuraResonanceStatus,
            PerceivedAmbientAspect: viewer.LastAmbientAmount > VitalAuraField.MinUsableAmount ? viewer.LastAmbientAspect : null,
            PerceivedAmbientDensity: MathF.Round(viewer.LastAmbientDensity, 2),
            PerceivedAmbientAmount: MathF.Round(viewer.LastAmbientAmount, 1));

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
        public float LastAmbientAmount { get; set; }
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
