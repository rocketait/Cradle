namespace Game.Core.Models;

/// <summary>
/// Represents an active client connection currently bound to a character in the live <see cref="Simulation.TickEngine"/>.
/// </summary>
public sealed record ActiveSession(
    string ConnectionId,
    Guid CharacterId,
    Guid AccountId,
    string CharacterName,
    string ZoneId,
    DateTime EnteredAtUtc,
    float X = 0f,
    float Y = 0f);
