using Game.Core.Models;
using Game.Core.Rules;
using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Instance-scoped authoritative simulation loop, spatial chunk index, and active session tracker.
/// Uses <see cref="PeriodicTimer"/> with zero global static simulation state so multiple
/// instances can run side-by-side cleanly (including in automated tests).
/// </summary>
public sealed class TickEngine
{
    public const int MinTickRatePerSecond = 1;
    public const int MaxTickRatePerSecond = 60;

    private readonly object _simLock = new();
    private readonly Dictionary<string, SimulatedPlayer> _players = new(StringComparer.Ordinal);
    private readonly SpatialGrid _spatialGrid = new();
    private readonly StageRuleSetRegistry _stageRules;
    private int _tickRatePerSecond;
    private long _currentTick;

    public TickEngine(int tickRatePerSecond = 30, StageRuleSetRegistry? stageRules = null)
    {
        ValidateTickRate(tickRatePerSecond);
        _tickRatePerSecond = tickRatePerSecond;
        StartedAt = DateTime.UtcNow;
        _stageRules = stageRules ?? new StageRuleSetRegistry();
    }

    public int TickRatePerSecond => Volatile.Read(ref _tickRatePerSecond);

    /// <summary>
    /// Dynamically updates the fixed simulation tick rate (1–60 tps) without stopping the loop.
    /// Movement integrates using <c>1 / TickRatePerSecond</c> so player travel speed stays invariant.
    /// </summary>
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

    /// <summary>
    /// Advances the authoritative simulation by exactly one fixed tick (<c>1 / TickRatePerSecond</c> seconds).
    /// Exposed for deterministic unit tests.
    /// </summary>
    public long StepOnce()
    {
        var tick = Interlocked.Increment(ref _currentTick);
        var dt = 1f / TickRatePerSecond;
        var now = DateTime.UtcNow;

        lock (_simLock)
        {
            foreach (var player in _players.Values)
            {
                if (player.Input.IsZero)
                {
                    continue;
                }

                var ruleSet = _stageRules.Resolve(player.Character.Stage);
                var speed = ruleSet.BaseMoveSpeed;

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
        }

        return tick;
    }

    /// <summary>
    /// Runs the fixed-rate tick loop until <paramref name="cancellationToken"/> is triggered.
    /// Automatically adjusts <see cref="PeriodicTimer.Period"/> if <see cref="SetTickRate"/> is called live.
    /// </summary>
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

    /// <summary>
    /// Registers (or replaces) the active character session for a SignalR connection
    /// and inserts the character into the spatial chunk index.
    /// </summary>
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
        var chunk = ChunkCoord.FromPosition(copy.X, copy.Y);

        lock (_simLock)
        {
            // Clean up any existing session bound to this connection or this character ID.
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

    /// <summary>
    /// Sets the sanitized directional movement input for an active player connection.
    /// </summary>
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

    /// <summary>
    /// Removes the active session associated with a SignalR connection, if one exists.
    /// </summary>
    public bool LeaveWorld(string connectionId, out ActiveSession? removedSession) =>
        LeaveWorld(connectionId, out removedSession, out _);

    /// <summary>
    /// Removes the active session and returns the latest authoritative <see cref="PlayerCharacter"/>
    /// state (including final X/Y coordinates) for immediate SQL flush.
    /// </summary>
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

    /// <summary>
    /// Evicts any active sessions bound to a deleted character.
    /// </summary>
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

    /// <summary>
    /// Evicts any active sessions belonging to a deleted account.
    /// </summary>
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

    /// <summary>
    /// Builds a stage-filtered <see cref="WorldStateSnapshot"/> for a single connection,
    /// containing only entities within its zone and perception chunk radius (3x3 for Foundation).
    /// </summary>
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

    /// <summary>
    /// Builds stage-filtered <see cref="WorldStateSnapshot"/> payloads for every active connection.
    /// </summary>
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

    /// <summary>
    /// Returns cloned snapshots of characters whose authoritative state changed since the last drain
    /// so the host can enqueue them onto the write-behind persistence buffer.
    /// </summary>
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
                ChunkY: other.CurrentChunk.Y));
        }

        var raw = new WorldStateSnapshot(
            ServerTick: tick,
            ZoneId: viewer.Character.ZoneId,
            SelfCharacterId: viewer.Character.Id,
            ChunkX: viewer.CurrentChunk.X,
            ChunkY: viewer.CurrentChunk.Y,
            Entities: entities);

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

        public float FacingX { get; set; }

        public float FacingY { get; set; } = 1f;

        public bool IsDirtyForPersistence { get; set; }
    }
}
