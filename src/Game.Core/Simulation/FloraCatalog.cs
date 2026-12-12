using Game.Core.Models;
using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Plantable seeds, living flora tile helpers, natural growth, and the Thornvine living weapon.
/// </summary>
public static class FloraCatalog
{
    public const string TreeSeedId = "tree-seed";
    public const string BushSeedId = "bush-seed";
    public const string HerbSeedId = "herb-seed";
    public const string FlowerSeedId = "flower-seed";
    public const string VineSeedId = "vine-seed";
    public const string ThornvineSeedId = "thornvine-seed";
    public const string GrainSeedId = "grain-seed";
    public const string AuraTreeSeedId = "aura-tree-seed";
    public const string SacredAuraTreeSeedId = "sacred-aura-tree-seed";
    public const string HerbLeafId = "herb-leaf";
    public const string WoodenPegsId = "wooden-pegs";

    public const float NaturalGrowthPerSecond = 1.8f;
    public const float PlantCastSeconds = 2.4f;
    public const float PlantReach = 1.6f;

    public const float ThornvinePulseSeconds = 1.25f;
    public const float ThornvineRadius = 1.55f;
    public const float ThornvineBaseDamage = 7.5f;
    public const float ThornvineVerticalDelta = 1.0f;

    public static readonly IReadOnlyList<string> AllSeedIds =
    [
        TreeSeedId,
        BushSeedId,
        HerbSeedId,
        FlowerSeedId,
        VineSeedId,
        ThornvineSeedId,
        GrainSeedId,
        AuraTreeSeedId,
        SacredAuraTreeSeedId,
        ..ValleyCraftExpansionCatalog.AuraFloraSeedIds
    ];

    public static bool IsSeed(string? itemDefinitionId) =>
        !string.IsNullOrWhiteSpace(itemDefinitionId) &&
        (AllSeedIds.Any(id => string.Equals(id, itemDefinitionId.Trim(), StringComparison.OrdinalIgnoreCase)) ||
         ValleyCraftExpansionCatalog.IsAuraFloraSeed(itemDefinitionId));

    /// <summary>Tile type planted from a seed (Sapling for trees; mature forms for small plants).</summary>
    public static string? PlantedTileTypeForSeed(string? seedId)
    {
        if (string.IsNullOrWhiteSpace(seedId))
        {
            return null;
        }

        return seedId.Trim().ToLowerInvariant() switch
        {
            TreeSeedId => WorldTileTypes.Sapling,
            BushSeedId => WorldTileTypes.Bush,
            HerbSeedId => WorldTileTypes.Herb,
            FlowerSeedId => WorldTileTypes.Flower,
            VineSeedId => WorldTileTypes.Vine,
            ThornvineSeedId => WorldTileTypes.Thornvine,
            GrainSeedId => WorldTileTypes.GrainCrop,
            AuraTreeSeedId => WorldTileTypes.AuraTree,
            SacredAuraTreeSeedId => WorldTileTypes.SacredAuraTree,
            _ => ValleyCraftExpansionCatalog.PlantedTileTypeForAuraSeed(seedId)
        };
    }

    /// <summary>Starting health fraction when a seed is planted (growth / Life Madra fills the rest).</summary>
    public static float PlantedHealthFraction(string? tileType) =>
        WorldTileTypes.Normalize(tileType) switch
        {
            WorldTileTypes.Sapling => 0.55f,
            WorldTileTypes.Thornvine => 0.70f,
            WorldTileTypes.AuraTree => 0.50f,
            WorldTileTypes.SacredAuraTree => 0.45f,
            WorldTileTypes.GrainCrop => 0.35f,
            WorldTileTypes.FireBloom or WorldTileTypes.WaterLotus or WorldTileTypes.WindReed or
            WorldTileTypes.EarthMoss or WorldTileTypes.SwordBramble => 0.42f,
            _ => 0.40f
        };

    public static string? MatureForm(string? tileType) =>
        WorldTileTypes.Normalize(tileType) switch
        {
            WorldTileTypes.Sapling => WorldTileTypes.Tree,
            _ => null
        };

    public static string? SeedDropForTile(string? tileType) =>
        WorldTileTypes.Normalize(tileType) switch
        {
            WorldTileTypes.Tree or WorldTileTypes.Sapling => TreeSeedId,
            WorldTileTypes.Bush => BushSeedId,
            WorldTileTypes.Herb => HerbSeedId,
            WorldTileTypes.Flower => FlowerSeedId,
            WorldTileTypes.Vine => VineSeedId,
            WorldTileTypes.Thornvine => ThornvineSeedId,
            WorldTileTypes.GrainCrop => GrainSeedId,
            WorldTileTypes.AuraTree => AuraTreeSeedId,
            WorldTileTypes.SacredAuraTree => SacredAuraTreeSeedId,
            _ => ValleyCraftExpansionCatalog.SeedDropForAuraTile(tileType)
        };

    /// <summary>
    /// Extra flora nodes for existing valleys (seeded once via <c>StarterExtraFloraSeeded</c>).
    /// </summary>
    public static IReadOnlyList<WorldTile> BuildStarterExtraFlora(string zoneId = "StartingValley_Center")
    {
        var list = new List<WorldTile>();
        var now = DateTime.UtcNow;

        void Add(int x, int y, string type)
        {
            var maxHp = WorldTileTypes.GetDefaultMaxHealth(type);
            var groundZ = TerrainHeightmap.EvaluateBaseZ(zoneId, x + 0.5f, y + 0.5f);
            var placeZ = WorldTileTypes.SnapZ(
                WorldTileTypes.ResolveGroundedPropZ(type, 0f, groundZ));
            list.Add(new WorldTile
            {
                Id = Guid.NewGuid(),
                ZoneId = zoneId,
                TileX = x,
                TileY = y,
                Z = placeZ,
                TileType = type,
                Health = maxHp,
                MaxHealth = maxHp,
                UpdatedAt = now
            });
        }

        Add(2, 9, WorldTileTypes.Herb);
        Add(-6, 7, WorldTileTypes.Herb);
        Add(8, 9, WorldTileTypes.Flower);
        Add(-4, 10, WorldTileTypes.Flower);
        Add(12, 2, WorldTileTypes.Vine);
        Add(-13, 3, WorldTileTypes.Vine);
        Add(15, 8, WorldTileTypes.Thornvine);
        Add(-14, 8, WorldTileTypes.Thornvine);

        return list;
    }
}
