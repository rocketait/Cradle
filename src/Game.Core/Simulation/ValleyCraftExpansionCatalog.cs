using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Valley craft expansion ids shared by inventory defs, recipes, and tests:
/// ranged weapons, trapping/riding/cooking/tailoring tools, aura flora seeds.
/// </summary>
public static class ValleyCraftExpansionCatalog
{
    // --- Ranged ---
    public const string HuntingBowId = "hunting-bow";
    public const string LightCrossbowId = "light-crossbow";
    public const string ThrowingKnifeId = "throwing-knife";
    public const string WoodenArrowBundleId = "wooden-arrow-bundle";

    // --- Trapping ---
    public const string SnareKitId = "snare-kit";
    public const string ArmedSnareId = "armed-snare";
    public const string TrapCageId = "trap-cage";

    // --- Riding ---
    public const string SimpleBridleId = "simple-bridle";
    public const string RidingSaddleId = "riding-saddle";

    // --- Cooking utensils ---
    public const string CookingPotId = "cooking-pot";
    public const string WoodenLadleId = "wooden-ladle";
    public const string CuttingBoardId = "cutting-board";

    // --- Tailoring ---
    public const string BoneNeedleId = "bone-needle";
    public const string TailorShearsId = "tailor-shears";
    public const string SpoolOfThreadId = "spool-of-thread";
    public const string ClothScrapId = "cloth-scrap";
    public const string LinenCloakId = "linen-cloak";
    public const string HideVestId = "hide-vest";
    public const string PaddedJacketId = "padded-jacket";

    // --- Aura flora seeds (aspect variants) ---
    public const string FireBloomSeedId = "fire-bloom-seed";
    public const string WaterLotusSeedId = "water-lotus-seed";
    public const string WindReedSeedId = "wind-reed-seed";
    public const string EarthMossSeedId = "earth-moss-seed";
    public const string SwordBrambleSeedId = "sword-bramble-seed";

    public static readonly IReadOnlyList<string> AuraFloraSeedIds =
    [
        FireBloomSeedId,
        WaterLotusSeedId,
        WindReedSeedId,
        EarthMossSeedId,
        SwordBrambleSeedId
    ];

    public static bool IsAuraFloraSeed(string? itemDefinitionId) =>
        !string.IsNullOrWhiteSpace(itemDefinitionId) &&
        AuraFloraSeedIds.Any(id => string.Equals(id, itemDefinitionId.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string? PlantedTileTypeForAuraSeed(string? seedId) =>
        seedId?.Trim().ToLowerInvariant() switch
        {
            FireBloomSeedId => WorldTileTypes.FireBloom,
            WaterLotusSeedId => WorldTileTypes.WaterLotus,
            WindReedSeedId => WorldTileTypes.WindReed,
            EarthMossSeedId => WorldTileTypes.EarthMoss,
            SwordBrambleSeedId => WorldTileTypes.SwordBramble,
            _ => null
        };

    public static string? SeedDropForAuraTile(string? tileType) =>
        WorldTileTypes.Normalize(tileType) switch
        {
            WorldTileTypes.FireBloom => FireBloomSeedId,
            WorldTileTypes.WaterLotus => WaterLotusSeedId,
            WorldTileTypes.WindReed => WindReedSeedId,
            WorldTileTypes.EarthMoss => EarthMossSeedId,
            WorldTileTypes.SwordBramble => SwordBrambleSeedId,
            _ => null
        };

    /// <summary>Aura livestock profiles that radiate Vital Aura while parked / led.</summary>
    public static (string Aspect, float Strength)? AuraEmissionForHauler(string? haulerProfile) =>
        HaulerMobilityProfiles.Normalize(haulerProfile) switch
        {
            HaulerMobilityProfiles.FireSheep => (AuraAspects.Fire, 0.55f),
            HaulerMobilityProfiles.LifeGoat => (AuraAspects.Life, 0.62f),
            HaulerMobilityProfiles.WaterChicken => (AuraAspects.Water, 0.48f),
            HaulerMobilityProfiles.EarthCow => (AuraAspects.Earth, 0.58f),
            _ => null
        };
}
