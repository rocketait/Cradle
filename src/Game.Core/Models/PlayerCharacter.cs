namespace Game.Core.Models;

/// <summary>
/// Represents a persistent player character in the world, including Sacred Arts core progression
/// and per-character cultivation stats/multipliers (ready for Iron Bodies, Cycling Techniques, and Elixirs).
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
    /// </summary>
    public string CoreAspect { get; set; } = "Pure";

    /// <summary>
    /// Target aspect currently tinting this core while cycling a compatible non-matching Vital Aura.
    /// </summary>
    public string? AttunementAspect { get; set; }

    /// <summary>
    /// Gradual affinity-shift progress (0–100%) toward <see cref="AttunementAspect"/>.
    /// </summary>
    public float AttunementProgress { get; set; } = 0f;

    /// <summary>
    /// Current Madra fullness in the core. Supports overcharging up to <see cref="OverchargeLimitRatio"/>
    /// and deficit casting down to -<see cref="UnderchargeLimitRatio"/>.
    /// </summary>
    public float MadraCurrent { get; set; } = 50f;

    /// <summary>
    /// Base Madra capacity of the core (expands permanently during fresh overcharge/undercharge swings).
    /// </summary>
    public float MadraMax { get; set; } = 100f;

    /// <summary>
    /// Continuous core advancement density across stages (0–100 Foundation, 100–200 Copper,
    /// 200–300 Iron, 300–400 Jade). Built by focusing positive stored Madra; never resets on breakthrough.
    /// </summary>
    public float CoreDensity { get; set; } = 0f;

    /// <summary>
    /// Current Madra channel strain (0–100%). Reaching 100% triggers a temporary Channel Burn lockout.
    /// </summary>
    public float ChannelHeat { get; set; } = 0f;

    /// <summary>
    /// Unique per-character seed persisted at creation for personal harmonic resonance discovery.
    /// </summary>
    public int ResonanceSeed { get; set; }

    // --- Per-Character Cultivation Stats & Multipliers ---

    /// <summary>
    /// Fraction of <see cref="MadraMax"/> (default 0.50 = 50%) the core must swing across
    /// to reset overcharge/undercharge core-growth diminishing returns.
    /// </summary>
    public float CoreSwingThreshold { get; set; } = 0.50f;

    /// <summary>
    /// Maximum overcharge ratio above base capacity (default 1.25 = 125% of MadraMax).
    /// </summary>
    public float OverchargeLimitRatio { get; set; } = 1.25f;

    /// <summary>
    /// Maximum negative deficit ratio below zero (default 0.25 = -25% of MadraMax).
    /// </summary>
    public float UnderchargeLimitRatio { get; set; } = 0.25f;

    /// <summary>
    /// Base passive core-affinity Madra regeneration per second.
    /// </summary>
    public float MadraRegenRate { get; set; } = 1.4f;

    /// <summary>
    /// Multiplier on Madra drawn while actively Cycling.
    /// </summary>
    public float CycleEfficiencyMultiplier { get; set; } = 1.0f;

    /// <summary>
    /// Multiplier on CoreDensity gained while actively Focusing.
    /// </summary>
    public float FocusEfficiencyMultiplier { get; set; } = 1.0f;

    /// <summary>
    /// Multiplier on Channel Strain applied by cycling, focusing, and casting (lower = stronger channels).
    /// </summary>
    public float ChannelStrainMultiplier { get; set; } = 1.0f;

    /// <summary>
    /// Base Channel Strain recovery per second when channels are resting.
    /// </summary>
    public float ChannelRecoveryRate { get; set; } = 22.0f;

    /// <summary>
    /// Multiplier on permanent <see cref="MadraMax"/> expansion during overcharge/undercharge swings.
    /// </summary>
    public float CoreGrowthMultiplier { get; set; } = 1.0f;

    /// <summary>
    /// Diminishing-return fatigue (0..1) on overcharge MadraMax growth; resets when Madra drops below CoreSwingThreshold.
    /// </summary>
    public float OverchargeFatigue { get; set; } = 0f;

    /// <summary>
    /// Diminishing-return fatigue (0..1) on negative-Madra MadraMax growth; resets when Madra rises above CoreSwingThreshold.
    /// </summary>
    public float UnderchargeFatigue { get; set; } = 0f;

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
        CoreSwingThreshold = CoreSwingThreshold,
        OverchargeLimitRatio = OverchargeLimitRatio,
        UnderchargeLimitRatio = UnderchargeLimitRatio,
        MadraRegenRate = MadraRegenRate,
        CycleEfficiencyMultiplier = CycleEfficiencyMultiplier,
        FocusEfficiencyMultiplier = FocusEfficiencyMultiplier,
        ChannelStrainMultiplier = ChannelStrainMultiplier,
        ChannelRecoveryRate = ChannelRecoveryRate,
        CoreGrowthMultiplier = CoreGrowthMultiplier,
        OverchargeFatigue = OverchargeFatigue,
        UnderchargeFatigue = UnderchargeFatigue,
        Version = Version,
        CreatedAt = CreatedAt,
        LastSeenAt = LastSeenAt
    };
}
