using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Places a zone's authored (local) tile/terrain rectangle into the continuous global XY lattice.
/// FlipScaleX/Y are ±1; Li uses FlipScaleY = -1 so its south tip abuts Floor's south tip.
/// </summary>
public sealed record ZonePlacement(
    string ZoneId,
    float OriginGX,
    float OriginGY,
    float FlipScaleX,
    float FlipScaleY,
    float LocalMinX,
    float LocalMinY,
    float LocalMaxX,
    float LocalMaxY)
{
    public float ToGlobalX(float localX) => OriginGX + FlipScaleX * localX;

    public float ToGlobalY(float localY) => OriginGY + FlipScaleY * localY;

    public float ToLocalX(float globalX) => FlipScaleX * (globalX - OriginGX);

    public float ToLocalY(float globalY) => FlipScaleY * (globalY - OriginGY);

    public int ToGlobalTileX(int localTileX) =>
        (int)MathF.Floor(ToGlobalX(localTileX) + (FlipScaleX < 0f ? -1e-4f : 0f));

    public int ToGlobalTileY(int localTileY) =>
        (int)MathF.Floor(ToGlobalY(localTileY) + (FlipScaleY < 0f ? -1e-4f : 0f));

    public bool ContainsLocal(float localX, float localY) =>
        localX >= LocalMinX && localX <= LocalMaxX &&
        localY >= LocalMinY && localY <= LocalMaxY;

    public bool ContainsGlobal(float globalX, float globalY) =>
        ContainsLocal(ToLocalX(globalX), ToLocalY(globalY));

    /// <summary>Axis-aligned bounds of this placement in global XY (inclusive).</summary>
    public (float MinX, float MinY, float MaxX, float MaxY) GlobalAabb
    {
        get
        {
            var x0 = ToGlobalX(LocalMinX);
            var x1 = ToGlobalX(LocalMaxX);
            var y0 = ToGlobalY(LocalMinY);
            var y1 = ToGlobalY(LocalMaxY);
            return (
                MathF.Min(x0, x1),
                MathF.Min(y0, y1),
                MathF.Max(x0, x1),
                MathF.Max(y0, y1));
        }
    }
}

/// <summary>Abutting global edge segment between two zones (free crossing anywhere along it).</summary>
public sealed record EdgeLink(
    string ZoneA,
    string ZoneB,
    float MinGX,
    float MaxGX,
    float MinGY,
    float MaxGY,
    string Label);

/// <summary>
/// Phase-1 Sacred Valley placements: Floor at origin, Wei north, Li south (Y-flipped), Kazan west;
/// remaining zones sit on non-overlapping islands. Tiles stay zone-local in SQL; compose at load.
/// </summary>
public static class ZonePlacementCatalog
{
    public const float ClanLocalReach = 80f;

    /// <summary>ServerConfigs key for one-time character XY migration to global coords.</summary>
    public const string GlobalPositionsMigratedConfigKey = "GlobalPositionsMigrated";

    private static ZonePlacement Clan(
        string zoneId,
        float originGX,
        float originGY,
        float flipScaleX = 1f,
        float flipScaleY = 1f) =>
        new(
            zoneId,
            originGX,
            originGY,
            flipScaleX,
            flipScaleY,
            -ClanLocalReach,
            -ClanLocalReach,
            ClanLocalReach,
            ClanLocalReach);

    private static ZonePlacement Island(string zoneId, float originGX, float originGY) =>
        Clan(zoneId, originGX, originGY);

    public static IReadOnlyList<ZonePlacement> All { get; } =
    [
        Clan(SacredValleyZoneCatalog.Ids.Floor, 0f, 0f),
        Clan(SacredValleyZoneCatalog.Ids.Wei, 0f, 160f),
        Clan(SacredValleyZoneCatalog.Ids.Li, 0f, -160f, flipScaleY: -1f),
        Clan(SacredValleyZoneCatalog.Ids.Kazan, -160f, 0f),

        // Non-overlapping islands well clear of the clan triangle AABB (~[-240,80]×[-240,240]).
        Island(SacredValleyZoneCatalog.Ids.Center, 400f, 0f),
        Island(SacredValleyZoneCatalog.Ids.SevenYearFestival, 0f, 400f),
        Island(SacredValleyZoneCatalog.Ids.BorderYoma, 400f, 400f),
        Island(SacredValleyZoneCatalog.Ids.BorderSamara, 800f, 0f),
        Island(SacredValleyZoneCatalog.Ids.BorderGreatfather, 400f, -400f),
        Island(SacredValleyZoneCatalog.Ids.BorderVenture, -400f, -400f),
        Island(SacredValleyZoneCatalog.Ids.HeavensGlory, 800f, 400f),
        Island(SacredValleyZoneCatalog.Ids.GoldenSword, -400f, 400f),
        Island(SacredValleyZoneCatalog.Ids.FallenLeaf, 800f, -400f),
        Island(SacredValleyZoneCatalog.Ids.HolyWind, -800f, 0f),
    ];

    private static readonly Dictionary<string, ZonePlacement> ById =
        All.ToDictionary(p => p.ZoneId, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<EdgeLink> ClanTriangleEdges { get; } =
    [
        new EdgeLink(
            SacredValleyZoneCatalog.Ids.Wei,
            SacredValleyZoneCatalog.Ids.Floor,
            MinGX: -12f,
            MaxGX: 12f,
            MinGY: 80f,
            MaxGY: 80f,
            Label: "Wei-Floor"),
        new EdgeLink(
            SacredValleyZoneCatalog.Ids.Li,
            SacredValleyZoneCatalog.Ids.Floor,
            MinGX: -12f,
            MaxGX: 12f,
            MinGY: -80f,
            MaxGY: -80f,
            Label: "Li-Floor"),
        new EdgeLink(
            SacredValleyZoneCatalog.Ids.Kazan,
            SacredValleyZoneCatalog.Ids.Floor,
            MinGX: -80f,
            MaxGX: -80f,
            MinGY: -12f,
            MaxGY: 12f,
            Label: "Kazan-Floor"),
    ];

    public static bool TryGet(string? zoneId, out ZonePlacement placement)
    {
        if (!string.IsNullOrWhiteSpace(zoneId) && ById.TryGetValue(zoneId.Trim(), out placement!))
        {
            return true;
        }

        placement = null!;
        return false;
    }

    public static ZonePlacement Get(string zoneId) =>
        TryGet(zoneId, out var p)
            ? p
            : throw new KeyNotFoundException($"No ZonePlacement for '{zoneId}'.");
}
