namespace Game.Server.Contracts;

/// <summary>
/// Admin request payload to spawn or refill a circular Vital Aura field in the live simulation.
/// </summary>
public sealed record SpawnAuraFieldRequest(
    string? ZoneId,
    string Aspect,
    float X,
    float Y,
    float Radius = 8f,
    float AmountPerCell = 220f,
    float Density = 1.5f);
