namespace Game.Core.Models;

/// <summary>
/// Definition of a Sacred Arts cycling technique with distinct bonuses and trade-offs.
/// Lays the groundwork for the interactive cycling mini-game by letting players choose how
/// each core draws Vital Aura, expands capacity, invests passive regen, or shapes affinities.
/// </summary>
public sealed record CyclingTechniqueDefinition(
    string Id,
    string DisplayName,
    string Summary,
    float AuraDrawRateMultiplier,
    float AuraToMadraEfficiency,
    float StrainMultiplier,
    float CoreGrowthMultiplier,
    float FatigueBuildMultiplier,
    float AffinityShiftMultiplier,
    float PassiveRegenGrowthPerSecond,
    bool IsPurifier);

/// <summary>
/// Registry of built-in cycling techniques available to cores.
/// </summary>
public static class CyclingTechniques
{
    public const string Balanced = "Balanced";
    public const string Wellspring = "Wellspring";
    public const string PurificationWheel = "PurificationWheel";
    public const string RavenousDraw = "RavenousDraw";
    public const string StillWater = "StillWater";
    public const string AspectImprint = "AspectImprint";
    public const string RefiningFilter = "RefiningFilter";

    public const float MaxPassiveRegenRate = 8.0f;

    private static readonly Dictionary<string, CyclingTechniqueDefinition> Definitions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [Balanced] = new(
                Id: Balanced,
                DisplayName: "Balanced Cycle",
                Summary: "Steady all-around Madra draw with standard strain and efficiency.",
                AuraDrawRateMultiplier: 1.0f,
                AuraToMadraEfficiency: 1.0f,
                StrainMultiplier: 1.0f,
                CoreGrowthMultiplier: 1.0f,
                FatigueBuildMultiplier: 1.0f,
                AffinityShiftMultiplier: 1.0f,
                PassiveRegenGrowthPerSecond: 0.004f,
                IsPurifier: false),

            [Wellspring] = new(
                Id: Wellspring,
                DisplayName: "Core Wellspring",
                Summary: "+Permanently grows this core's passive Madra regen (great in Foundation) | Trade-off: slower fill & minimal capacity stretch.",
                AuraDrawRateMultiplier: 0.60f,
                AuraToMadraEfficiency: 0.85f,
                StrainMultiplier: 0.90f,
                CoreGrowthMultiplier: 0.25f,
                FatigueBuildMultiplier: 1.0f,
                AffinityShiftMultiplier: 0.50f,
                PassiveRegenGrowthPerSecond: 0.020f,
                IsPurifier: false),

            [PurificationWheel] = new(
                Id: PurificationWheel,
                DisplayName: "Purification Wheel",
                Summary: "+2.4x core capacity growth & slower swing fatigue | Trade-off: +65% Channel Strain & slower fill.",
                AuraDrawRateMultiplier: 0.75f,
                AuraToMadraEfficiency: 0.95f,
                StrainMultiplier: 1.65f,
                CoreGrowthMultiplier: 2.40f,
                FatigueBuildMultiplier: 0.65f,
                AffinityShiftMultiplier: 0.70f,
                PassiveRegenGrowthPerSecond: 0.005f,
                IsPurifier: false),

            [RavenousDraw] = new(
                Id: RavenousDraw,
                DisplayName: "Ravenous Draw",
                Summary: "Frantic Expand↔Contract gulp (~84 BPM) — +75% faster Madra intake when pumping | Trade-off: 0.55x efficiency, drains area aura hard.",
                AuraDrawRateMultiplier: 3.35f,
                AuraToMadraEfficiency: 0.52f,
                StrainMultiplier: 1.35f,
                CoreGrowthMultiplier: 0.80f,
                FatigueBuildMultiplier: 1.20f,
                AffinityShiftMultiplier: 0.55f,
                PassiveRegenGrowthPerSecond: 0f,
                IsPurifier: false),

            [StillWater] = new(
                Id: StillWater,
                DisplayName: "Still Water",
                Summary: "-62% Channel Strain (safe near full or deficit) | Trade-off: slow cycling intake.",
                AuraDrawRateMultiplier: 0.45f,
                AuraToMadraEfficiency: 1.05f,
                StrainMultiplier: 0.38f,
                CoreGrowthMultiplier: 0.75f,
                FatigueBuildMultiplier: 0.90f,
                AffinityShiftMultiplier: 0.65f,
                PassiveRegenGrowthPerSecond: 0.005f,
                IsPurifier: false),

            [AspectImprint] = new(
                Id: AspectImprint,
                DisplayName: "Aspect Imprint",
                Summary: "Slow outer-ring soak (~28 BPM) — +3.1x affinity blending when held wide & steady | Trade-off: slow Madra fill; pumping ruins the imprint.",
                AuraDrawRateMultiplier: 0.70f,
                AuraToMadraEfficiency: 0.70f,
                StrainMultiplier: 1.05f,
                CoreGrowthMultiplier: 0.55f,
                FatigueBuildMultiplier: 0.90f,
                AffinityShiftMultiplier: 3.10f,
                PassiveRegenGrowthPerSecond: 0f,
                IsPurifier: false),

            [RefiningFilter] = new(
                Id: RefiningFilter,
                DisplayName: "Refining Filter",
                Summary: "Purifies mixed core toward chosen aspect & pulls ONLY that aspect from mixed aura | Trade-off: slower & wastes extra aura.",
                AuraDrawRateMultiplier: 1.15f,
                AuraToMadraEfficiency: 0.55f,
                StrainMultiplier: 1.10f,
                CoreGrowthMultiplier: 0.50f,
                FatigueBuildMultiplier: 1.0f,
                AffinityShiftMultiplier: 1.40f,
                PassiveRegenGrowthPerSecond: 0f,
                IsPurifier: true)
        };

    public static IReadOnlyList<CyclingTechniqueDefinition> All { get; } = Definitions.Values.ToArray();

    public static bool IsValid(string? id) =>
        !string.IsNullOrWhiteSpace(id) && Definitions.ContainsKey(id.Trim());

    public static string Normalize(string? id) =>
        !string.IsNullOrWhiteSpace(id) && Definitions.TryGetValue(id.Trim(), out var def)
            ? def.Id
            : Balanced;

    public static CyclingTechniqueDefinition Get(string? id) =>
        !string.IsNullOrWhiteSpace(id) && Definitions.TryGetValue(id.Trim(), out var def)
            ? def
            : Definitions[Balanced];
}
