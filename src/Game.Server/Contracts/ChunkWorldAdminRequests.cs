namespace Game.Server.Contracts;

public sealed record ChunkWorldNudgePlacementRequest(
    float? OriginGX = null,
    float? OriginGY = null,
    float? DeltaGX = null,
    float? DeltaGY = null,
    bool? ShiftLinkedEdges = true);

public sealed record ChunkWorldUpdateEdgeRequest(
    float? MinGX = null,
    float? MaxGX = null,
    float? MinGY = null,
    float? MaxGY = null,
    float? DeltaGX = null,
    float? DeltaGY = null,
    bool? IsWalkable = null);

public sealed record ChunkWorldWalkableRequest(bool IsWalkable);

public sealed record ChunkWorldBakeRequest(string? EdgeLabel = null);

public sealed record ChunkWorldTeleportRequest(string EdgeLabel, string? CharacterName = null);
