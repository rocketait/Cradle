namespace Game.Core.Models;

/// <summary>
/// Periodic server heartbeat payload broadcast to connected clients over SignalR.
/// </summary>
public sealed record ServerStatusSnapshot(
    long CurrentTick,
    int TickRate,
    int ActivePlayerCount,
    double ServerUptimeSeconds,
    bool DatabaseConnected);
