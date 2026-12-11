using Game.Core.Models;

namespace Game.Server.Contracts;

/// <summary>
/// Admin request payload to spawn or refill a circular Vital Aura field (optionally mixed with a secondary aspect).
/// </summary>
public sealed record SpawnAuraFieldRequest(
    string? ZoneId,
    string Aspect,
    float X,
    float Y,
    float Radius = 8f,
    float AmountPerCell = 220f,
    float Density = 1.5f,
    string? SecondaryAspect = null,
    float SecondaryRatio = 0.40f,
    float Z = 0f,
    string? Name = null,
    string? SourceKind = null,
    float RegenPerSecond = 0f,
    bool PersistToSql = true);

/// <summary>
/// Standard response for SignalR core management operations (selecting core, changing cycling technique, splitting core).
/// </summary>
public sealed record CoreOperationResult(
    bool Success,
    string Message,
    PlayerCharacter? Character = null);
