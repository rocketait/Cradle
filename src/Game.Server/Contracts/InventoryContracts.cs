namespace Game.Server.Contracts;

public sealed record SpawnWorldContainerRequest(
    string ContainerType,
    string? Name,
    string? ZoneId,
    float X,
    float Y,
    float Z = 0f);

public sealed record GrantItemRequest(
    string ItemDefinitionId,
    int Quantity = 1,
    Guid? ContainerId = null);
