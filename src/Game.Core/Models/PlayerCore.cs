namespace Game.Core.Models;

/// <summary>
/// Represents one independent Madra core belonging to a <see cref="PlayerCharacter"/>.
/// Stores per-core Madra pool, continuous density, mixed affinity composition, passive regen,
/// cycling technique, and growth/swing stats so players can split cores and cultivate distinct Paths.
/// </summary>
public sealed class PlayerCore
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid CharacterId { get; set; }

    /// <summary>
    /// 0-based order of this core (0 = Primary Core, 1 = Twin Core, 2 = Third Core).
    /// </summary>
    public int CoreIndex { get; set; }

    public string Name { get; set; } = "Primary Core";

    /// <summary>
    /// Normalized JSON map of aspect weights summing to 1.0 (e.g. {"Pure":1} or {"Fire":0.6,"Sword":0.4}).
    /// </summary>
    public string AspectCompositionJson { get; set; } = CoreAspectMix.SingleAspectJson(AuraAspects.Pure);

    /// <summary>
    /// Currently selected cycling technique ID for this core (see <see cref="CyclingTechniques"/>).
    /// </summary>
    public string ActiveCyclingTechnique { get; set; } = CyclingTechniques.Balanced;

    /// <summary>
    /// Optional target aspect isolated when cycling with <see cref="CyclingTechniques.RefiningFilter"/>.
    /// </summary>
    public string? TargetPurifyAspect { get; set; }

    /// <summary>
    /// Optional player-chosen target aspect ratio JSON (e.g. {"Fire":0.6,"Sword":0.4}).
    /// Makes cycling faster toward the goal and more resistant to drifting away from it.
    /// </summary>
    public string? TargetAspectRatioJson { get; set; }

    public float MadraCurrent { get; set; } = 50f;

    public float MadraMax { get; set; } = 100f;

    /// <summary>
    /// Continuous core advancement density across stages (0–100 Foundation, 100–200 Copper, 200–300 Iron, etc.).
    /// </summary>
    public float CoreDensity { get; set; } = 0f;

    public float CoreSwingThreshold { get; set; } = 0.50f;

    public float OverchargeLimitRatio { get; set; } = 1.25f;

    public float UnderchargeLimitRatio { get; set; } = 0.25f;

    public float MadraRegenRate { get; set; } = 0.18f;

    public float CycleEfficiencyMultiplier { get; set; } = 1.0f;

    public float FocusEfficiencyMultiplier { get; set; } = 1.0f;

    public float CoreGrowthMultiplier { get; set; } = 1.0f;

    public float OverchargeFatigue { get; set; } = 0f;

    public float UnderchargeFatigue { get; set; } = 0f;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string GetDominantAspect() => CoreAspectMix.GetDominantAspect(CoreAspectMix.Parse(AspectCompositionJson));

    public string GetAspectSummary() => CoreAspectMix.FormatSummary(CoreAspectMix.Parse(AspectCompositionJson));

    public string? GetTargetRatioSummary() =>
        string.IsNullOrWhiteSpace(TargetAspectRatioJson)
            ? null
            : CoreAspectMix.FormatSummary(CoreAspectMix.Parse(TargetAspectRatioJson));

    public PlayerCore Clone() => new()
    {
        Id = Id,
        CharacterId = CharacterId,
        CoreIndex = CoreIndex,
        Name = Name,
        AspectCompositionJson = AspectCompositionJson,
        ActiveCyclingTechnique = ActiveCyclingTechnique,
        TargetPurifyAspect = TargetPurifyAspect,
        TargetAspectRatioJson = TargetAspectRatioJson,
        MadraCurrent = MadraCurrent,
        MadraMax = MadraMax,
        CoreDensity = CoreDensity,
        CoreSwingThreshold = CoreSwingThreshold,
        OverchargeLimitRatio = OverchargeLimitRatio,
        UnderchargeLimitRatio = UnderchargeLimitRatio,
        MadraRegenRate = MadraRegenRate,
        CycleEfficiencyMultiplier = CycleEfficiencyMultiplier,
        FocusEfficiencyMultiplier = FocusEfficiencyMultiplier,
        CoreGrowthMultiplier = CoreGrowthMultiplier,
        OverchargeFatigue = OverchargeFatigue,
        UnderchargeFatigue = UnderchargeFatigue,
        CreatedAt = CreatedAt
    };
}
