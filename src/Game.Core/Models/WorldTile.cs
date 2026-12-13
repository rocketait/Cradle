namespace Game.Core.Models;

/// <summary>
/// Canonical tile/structure kinds placed in 3D world space at (ZoneId, TileX, TileY, Z).
/// Directional stairs act as smooth continuous ramps rising +1.0 Z across the tile in their facing direction.
/// </summary>
public static class WorldTileTypes
{
    public const string Empty = "Empty";
    public const string StoneFloor = "StoneFloor";
    public const string WoodFloor = "WoodFloor";
    public const string StoneWall = "StoneWall";
    public const string WoodWall = "WoodWall";
    public const string Railing = "Railing";
    public const string StairsNorth = "StairsNorth"; // Rises +1.0 Z as you move North (decreasing Y)
    public const string StairsSouth = "StairsSouth"; // Rises +1.0 Z as you move South (increasing Y)
    public const string StairsEast = "StairsEast";   // Rises +1.0 Z as you move East  (increasing X)
    public const string StairsWest = "StairsWest";   // Rises +1.0 Z as you move West  (decreasing X)
    public const string Tree = "Tree";
    public const string Rock = "Rock";
    public const string Boulder = "Boulder";
    public const string Bush = "Bush";
    public const string Sapling = "Sapling";
    public const string Herb = "Herb";
    public const string Flower = "Flower";
    public const string Vine = "Vine";
    /// <summary>Hostile living flora — pulses thorn damage to nearby Sacred Artists.</summary>
    public const string Thornvine = "Thornvine";
    /// <summary>Mundane grain stand — reaped with sickle/scythe.</summary>
    public const string GrainCrop = "GrainCrop";
    /// <summary>Vital Aura flora — radiates ambient Life Madra (distinct from mundane trees).</summary>
    public const string AuraTree = "AuraTree";
    /// <summary>Rare, dense aura flora — stronger Life presence; Sacred Valley lore hooks.</summary>
    public const string SacredAuraTree = "SacredAuraTree";
    /// <summary>Wooden post for hitching led livestock with a rope.</summary>
    public const string HitchPost = "HitchPost";
    /// <summary>Road signpost — destination text lives in SacredValleyPathNetworkCatalog.Signs.</summary>
    public const string Signpost = "Signpost";
    /// <summary>Fire-aspected bloom — radiates Fire Vital Aura.</summary>
    public const string FireBloom = "FireBloom";
    /// <summary>Water-aspected lotus — radiates Water Vital Aura.</summary>
    public const string WaterLotus = "WaterLotus";
    /// <summary>Wind-aspected reed stand — radiates Wind Vital Aura.</summary>
    public const string WindReed = "WindReed";
    /// <summary>Earth-aspected moss carpet — radiates Earth Vital Aura.</summary>
    public const string EarthMoss = "EarthMoss";
    /// <summary>Sword-aspected bramble — radiates Sword Vital Aura.</summary>
    public const string SwordBramble = "SwordBramble";

    public const float WallHeight = 1.0f;
    public const float RailingHeight = 0.65f;
    public const float StairRise = 1.0f;

    public static readonly IReadOnlyList<string> All =
    [
        Empty,
        StoneFloor,
        WoodFloor,
        StoneWall,
        WoodWall,
        Railing,
        StairsNorth,
        StairsSouth,
        StairsEast,
        StairsWest,
        Tree,
        Rock,
        Boulder,
        Bush,
        Sapling,
        Herb,
        Flower,
        Vine,
        Thornvine,
        GrainCrop,
        AuraTree,
        SacredAuraTree,
        HitchPost,
        Signpost,
        FireBloom,
        WaterLotus,
        WindReed,
        EarthMoss,
        SwordBramble
    ];

    public static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        All.Any(t => string.Equals(t, value.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string Normalize(string? value) =>
        All.FirstOrDefault(t => string.Equals(t, value?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Empty;

    public static bool IsWall(string tileType) =>
        tileType is StoneWall or WoodWall;

    public static bool IsNaturalProp(string tileType) =>
        tileType is Tree or Rock or Boulder or Bush or Sapling or Herb or Flower or Vine or Thornvine or
            GrainCrop or AuraTree or SacredAuraTree or HitchPost or Signpost or
            FireBloom or WaterLotus or WindReed or EarthMoss or SwordBramble;

    /// <summary>
    /// Effective world Z for trees/rocks/plants sitting on open terrain.
    /// Seeded and older rows often store <c>Z = 0</c> even on rolling hills; treat those as grounded to the
    /// heightfield so they are not mistaken for subterranean cellar tiles and so vertical reach matches the hillside.
    /// True elevated props (roofs/platforms) and deep cellar placements keep their stored Z.
    /// </summary>
    public static float ResolveGroundedPropZ(string? tileType, float storedZ, float terrainZ)
    {
        if (!IsNaturalProp(Normalize(tileType)))
        {
            return SnapZ(storedZ);
        }

        var z = SnapZ(storedZ);

        // Already flush with (or slightly above/below) the local surface — glue to continuous terrain.
        if (MathF.Abs(z - terrainZ) <= 0.25f)
        {
            return terrainZ;
        }

        // Legacy flat seeds (Z≈0 / 0.25) must glue to outdoor terrain on hills AND basins.
        // Without this, Z=0 over a negative heightfield looks like a floating roof → cutaway + no collision.
        var looksLikeLegacyFlatSeed = z >= -0.01f && z <= 0.26f;
        if (looksLikeLegacyFlatSeed)
        {
            return terrainZ;
        }

        // Below the heightfield: ground hillside flora unless it's a true deep cellar plant.
        if (z < terrainZ - 0.15f)
        {
            var deepCellar = z <= terrainZ - 1.0f && z < -0.2f;
            if (!deepCellar)
            {
                return terrainZ;
            }
        }

        return z;
    }

    /// <summary>Flora that Life Madra can nurture (heal / mature). Rocks and walls stay non-living.</summary>
    public static bool IsLivingFlora(string? tileType)
    {
        var type = Normalize(tileType);
        return type is Tree or Bush or Sapling or Herb or Flower or Vine or Thornvine or
            GrainCrop or AuraTree or SacredAuraTree or
            FireBloom or WaterLotus or WindReed or EarthMoss or SwordBramble;
    }

    /// <summary>Flora that radiates Vital Aura into the ambient field (not mundane timber).</summary>
    public static bool IsAuraFlora(string? tileType)
    {
        var type = Normalize(tileType);
        return type is AuraTree or SacredAuraTree or
            FireBloom or WaterLotus or WindReed or EarthMoss or SwordBramble;
    }

    public static bool BlocksMovement(string tileType) =>
        tileType is StoneWall or WoodWall or Railing or Tree or Rock or Boulder or Thornvine or
            AuraTree or SacredAuraTree;

    public static bool BlocksProjectiles(string tileType) =>
        tileType is StoneWall or WoodWall or Tree or Rock or Boulder or Bush or Sapling or Vine or Thornvine or
            AuraTree or SacredAuraTree;

    public static bool IsFloor(string tileType) =>
        tileType is StoneFloor or WoodFloor;

    public static bool IsStairs(string tileType) =>
        tileType is StairsNorth or StairsSouth or StairsEast or StairsWest;

    public static bool IsWalkableSurface(string tileType) =>
        IsFloor(tileType) || IsStairs(tileType);

    /// <summary>
    /// Default structural durability (MaxHealth) for each world tile material type.
    /// </summary>
    public static float GetDefaultMaxHealth(string tileType) => tileType switch
    {
        StoneWall => 400f,
        StoneFloor => 360f,
        WoodWall => 180f,
        WoodFloor => 150f,
        Railing => 100f,
        StairsNorth or StairsSouth or StairsEast or StairsWest => 220f,
        Tree => 260f,
        Rock => 220f,
        Boulder => 480f,
        Bush => 70f,
        Sapling => 90f,
        Herb => 35f,
        Flower => 28f,
        Vine => 55f,
        Thornvine => 120f,
        GrainCrop => 45f,
        FireBloom => 40f,
        WaterLotus => 38f,
        WindReed => 36f,
        EarthMoss => 42f,
        SwordBramble => 70f,
        AuraTree => 320f,
        SacredAuraTree => 420f,
        HitchPost => 140f,
        Signpost => 120f,
        _ => 200f
    };

    /// <summary>
    /// Quantizes a float Z elevation to 0.25-unit increments (e.g. 0.0, 0.25, 0.5, 1.0, -1.0)
    /// so stacked tiles at the same (TileX, TileY) have clean, deterministic SQL keys.
    /// </summary>
    public static float SnapZ(float z) =>
        MathF.Round(Math.Clamp(z, -16f, 32f) * 4f) / 4f;

    /// <summary>
    /// Integer quarter-unit key for exact dictionary/SQL lookup of Z elevation.
    /// </summary>
    public static int ToZKey(float z) =>
        (int)MathF.Round(SnapZ(z) * 4f);

    /// <summary>
    /// Evaluates the exact continuous standing height Z on a stair ramp for world coordinate (x, y).
    /// </summary>
    public static float EvaluateStairHeight(string stairType, int tileX, int tileY, float baseZ, float worldX, float worldY)
    {
        var localX = Math.Clamp(worldX - tileX, 0f, 1f);
        var localY = Math.Clamp(worldY - tileY, 0f, 1f);
        var progress = stairType switch
        {
            StairsNorth => 1f - localY, // south edge = baseZ, north edge = baseZ + 1
            StairsSouth => localY,      // north edge = baseZ, south edge = baseZ + 1
            StairsEast => localX,       // west edge  = baseZ, east edge  = baseZ + 1
            StairsWest => 1f - localX,  // east edge  = baseZ, west edge  = baseZ + 1
            _ => 0f
        };

        return baseZ + progress * StairRise;
    }
}

/// <summary>
/// Persistent 3D world tile/structure placed at (ZoneId, TileX, TileY, Z) and stored in SQL (<c>WorldTiles</c>).
/// </summary>
public sealed class WorldTile
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string ZoneId { get; set; } = "StartingValley_Center";

    public int TileX { get; set; }

    public int TileY { get; set; }

    /// <summary>
    /// Base elevation Z in world height units (0.0 = ground, 1.0 = one story up, -1.0 = one level underground).
    /// Snapped to 0.25-unit increments.
    /// </summary>
    public float Z { get; set; }

    public string TileType { get; set; } = WorldTileTypes.StoneFloor;

    public float Health { get; set; } = 180f;

    public float MaxHealth { get; set; } = 180f;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public WorldTile Clone() => new()
    {
        Id = Id,
        ZoneId = ZoneId,
        TileX = TileX,
        TileY = TileY,
        Z = Z,
        TileType = TileType,
        Health = Health,
        MaxHealth = MaxHealth,
        UpdatedAt = UpdatedAt
    };
}
