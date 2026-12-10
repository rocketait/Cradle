using System.Collections.Concurrent;
using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Instance-scoped authoritative simulation heartbeat and active session tracker.
/// Uses <see cref="PeriodicTimer"/> with zero global static simulation state so multiple
/// instances can run side-by-side cleanly (including in automated tests).
/// </summary>
public sealed class TickEngine
{
    private readonly ConcurrentDictionary<string, ActiveSession> _activeSessions = new(StringComparer.Ordinal);
    private long _currentTick;

    public TickEngine(int tickRatePerSecond = 20)
    {
        if (tickRatePerSecond <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(tickRatePerSecond),
                tickRatePerSecond,
                "Tick rate must be greater than zero.");
        }

        TickRatePerSecond = tickRatePerSecond;
        StartedAt = DateTime.UtcNow;
    }

    public int TickRatePerSecond { get; }

    public DateTime StartedAt { get; }

    public long CurrentTick => Interlocked.Read(ref _currentTick);

    public int ActivePlayerCount => _activeSessions.Count;

    public double UptimeSeconds => Math.Max(0, (DateTime.UtcNow - StartedAt).TotalSeconds);

    /// <summary>
    /// Advances the simulation clock by exactly one tick. Exposed for deterministic unit tests.
    /// </summary>
    public long StepOnce() => Interlocked.Increment(ref _currentTick);

    /// <summary>
    /// Runs the fixed-rate tick loop until <paramref name="cancellationToken"/> is triggered.
    /// </summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var interval = TimeSpan.FromSeconds(1.0 / TickRatePerSecond);
        using var timer = new PeriodicTimer(interval);

        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                StepOnce();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Expected during graceful host shutdown.
        }
    }

    /// <summary>
    /// Registers (or replaces) the active character session for a SignalR connection.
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

        _activeSessions[connectionId] = session;
        return session;
    }

    /// <summary>
    /// Removes the active session associated with a SignalR connection, if one exists.
    /// </summary>
    public bool LeaveWorld(string connectionId, out ActiveSession? removedSession)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            removedSession = null;
            return false;
        }

        return _activeSessions.TryRemove(connectionId, out removedSession);
    }

    public bool TryGetSession(string connectionId, out ActiveSession? session) =>
        _activeSessions.TryGetValue(connectionId, out session);

    /// <summary>
    /// Evicts any active sessions bound to a deleted character.
    /// </summary>
    public IReadOnlyList<ActiveSession> RemoveSessionsForCharacter(Guid characterId)
    {
        var removed = new List<ActiveSession>();
        foreach (var pair in _activeSessions)
        {
            if (pair.Value.CharacterId == characterId && _activeSessions.TryRemove(pair.Key, out var session))
            {
                removed.Add(session);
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
        foreach (var pair in _activeSessions)
        {
            if (pair.Value.AccountId == accountId && _activeSessions.TryRemove(pair.Key, out var session))
            {
                removed.Add(session);
            }
        }

        return removed;
    }

    public IReadOnlyCollection<ActiveSession> GetActiveSessions() => _activeSessions.Values.ToArray();

    public ServerStatusSnapshot CreateStatusSnapshot(bool databaseConnected) =>
        new(
            CurrentTick: CurrentTick,
            TickRate: TickRatePerSecond,
            ActivePlayerCount: ActivePlayerCount,
            ServerUptimeSeconds: Math.Round(UptimeSeconds, 1),
            DatabaseConnected: databaseConnected);
}
