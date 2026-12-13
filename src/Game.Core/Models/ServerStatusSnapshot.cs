namespace Game.Core.Models;

/// <summary>
/// Periodic server heartbeat payload broadcast to connected clients over SignalR.
/// </summary>
public sealed record ServerStatusSnapshot(
    long CurrentTick,
    int TickRate,
    int ActivePlayerCount,
    double ServerUptimeSeconds,
    bool DatabaseConnected,
    /// <summary>Target world-state broadcast rate while the player is actively moving/fighting (~10).</summary>
    int WorldStateSendHz = 10);
