namespace Game.Core.Models;

/// <summary>
/// Represents a persistent player character in the world, including Sacred Arts core progression.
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
    /// Dominant madra aspect stored in this character's core (Foundation starts as "Pure").
    /// Cycling matching Vital Aura accelerates Madra gain; cycling compatible aura gradually shifts affinity.
    /// </summary>
    public string CoreAspect { get; set; } = "Pure";

    /// <summary>
    /// Target aspect currently tinting this core while cycling a compatible non-matching Vital Aura.
    /// </summary>
    public string? AttunementAspect { get; set; }

    /// <summary>
    /// Gradual affinity-shift progress (0–100%) toward <see cref="AttunementAspect"/>.
    /// Reaching 100% permanently shifts <see cref="CoreAspect"/>.
    /// </summary>
    public float AttunementProgress { get; set; } = 0f;

    /// <summary>
    /// Current Madra fullness in the core. Can be temporarily overfilled up to 125% of <see cref="MadraMax"/>
    /// to stretch and permanently grow core capacity.
    /// </summary>
    public float MadraCurrent { get; set; } = 50f;

    /// <summary>
    /// Base Madra capacity of the core (expands permanently when cycling in the overfill zone).
    /// </summary>
    public float MadraMax { get; set; } = 100f;

    /// <summary>
    /// Core advancement density (0–100%). Built by focusing/compressing stored Madra; reaching 100%
    /// unlocks breakthrough to the next advancement stage.
    /// </summary>
    public float CoreDensity { get; set; } = 0f;

    /// <summary>
    /// Current Madra channel heat (0–100%). Reaching 100% triggers a temporary Madra Burn lockout.
    /// </summary>
    public float ChannelHeat { get; set; } = 0f;

    /// <summary>
    /// Unique per-character seed persisted at creation for personal harmonic resonance discovery.
    /// </summary>
    public int ResonanceSeed { get; set; }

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
        CoreAspect = CoreAspect,
        AttunementAspect = AttunementAspect,
        AttunementProgress = AttunementProgress,
        MadraCurrent = MadraCurrent,
        MadraMax = MadraMax,
        CoreDensity = CoreDensity,
        ChannelHeat = ChannelHeat,
        ResonanceSeed = ResonanceSeed,
        Version = Version,
        CreatedAt = CreatedAt,
        LastSeenAt = LastSeenAt
    };
}
