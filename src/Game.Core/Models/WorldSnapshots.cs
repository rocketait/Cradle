namespace Game.Core.Models;

/// <summary>
/// Authoritative state of a single visible player entity sent to clients on world ticks.
/// </summary>
public sealed record WorldEntitySnapshot(
    Guid CharacterId,
    string Name,
    string Stage,
    string ZoneId,
    float X,
    float Y,
    float FacingX,
    float FacingY,
    int ChunkX,
    int ChunkY);

/// <summary>
/// Stage-filtered world snapshot scoped to a specific player's zone and spatial chunk neighborhood.
/// </summary>
public sealed record WorldStateSnapshot(
    long ServerTick,
    string ZoneId,
    Guid SelfCharacterId,
    int ChunkX,
    int ChunkY,
    IReadOnlyList<WorldEntitySnapshot> Entities);
