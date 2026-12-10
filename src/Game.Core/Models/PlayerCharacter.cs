namespace Game.Core.Models;

/// <summary>
/// Represents a persistent player character in the world.
/// Uses <see cref="Version"/> as an optimistic concurrency token when flushing state to SQL.
/// </summary>
public sealed class PlayerCharacter
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid AccountId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Stage { get; set; } = "Foundation";

    public string ZoneId { get; set; } = "StartingValley_Center";

    public float X { get; set; } = 0f;

    public float Y { get; set; } = 0f;

    /// <summary>
    /// Monotonically incremented optimistic concurrency token persisted to SQL.
    /// </summary>
    public int Version { get; set; } = 1;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Updated through the write-behind cache when the character enters, leaves, or interacts with the world.
    /// </summary>
    public DateTime LastSeenAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Creates an isolated copy so callers or persistence snapshots never share mutable references.
    /// </summary>
    public PlayerCharacter Clone() => new()
    {
        Id = Id,
        AccountId = AccountId,
        Name = Name,
        Stage = Stage,
        ZoneId = ZoneId,
        X = X,
        Y = Y,
        Version = Version,
        CreatedAt = CreatedAt,
        LastSeenAt = LastSeenAt
    };
}
