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

    /// <summary>Half-extent used for bake halo checks (max of |LocalMin/Max|).</summary>
    public float LocalReach =>
        MathF.Max(
            MathF.Max(MathF.Abs(LocalMinX), MathF.Abs(LocalMaxX)),
            MathF.Max(MathF.Abs(LocalMinY), MathF.Abs(LocalMaxY)));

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
    string Label,
    bool IsWalkable = true)
{
    public float MidGX => 0.5f * (MinGX + MaxGX);

    public float MidGY => 0.5f * (MinGY + MaxGY);

    public bool IsHorizontal => MathF.Abs(MaxGY - MinGY) < 0.01f;

    public bool IsVertical => MathF.Abs(MaxGX - MinGX) < 0.01f;

    public EdgeLink WithBounds(float minGX, float maxGX, float minGY, float maxGY) =>
        this with
        {
            MinGX = MathF.Min(minGX, maxGX),
            MaxGX = MathF.Max(minGX, maxGX),
            MinGY = MathF.Min(minGY, maxGY),
            MaxGY = MathF.Max(minGY, maxGY)
        };

    public EdgeLink Shifted(float dx, float dy) =>
        this with
        {
            MinGX = MinGX + dx,
            MaxGX = MaxGX + dx,
            MinGY = MinGY + dy,
            MaxGY = MaxGY + dy
        };
}

/// <summary>One sample along an EdgeLink for admin Δh heatmap preview.</summary>
public sealed record EdgeHeightSample(
    string Label,
    float GX,
    float GY,
    float DeltaH);

/// <summary>
/// Sacred Valley placements on one global lattice.
/// Phase 1 clan triangle (Floor origin, Wei N, Li S+flip, Kazan W) is frozen.
/// Phase 3 seats borders / schools / festival on StubReach pads abutting clan tips — additive only.
/// </summary>
public static class ZonePlacementCatalog
{
    public const float ClanLocalReach = 80f;

    /// <summary>
    /// Local half-extent for border / school / festival / basin pads (matches path-network StubReach).
    /// </summary>
    public const float StubLocalReach = 40f;

    /// <summary>Half-width of authored EdgeLink segments around a corridor tip (±).</summary>
    public const float EdgeLinkHalfWidth = 12f;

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

    private static ZonePlacement Stub(string zoneId, float originGX, float originGY) =>
        new(
            zoneId,
            originGX,
            originGY,
            1f,
            1f,
            -StubLocalReach,
            -StubLocalReach,
            StubLocalReach,
            StubLocalReach);

    private static EdgeLink Horizontal(
        string zoneA,
        string zoneB,
        float gy,
        float centerGX,
        string label) =>
        new(
            zoneA,
            zoneB,
            MinGX: centerGX - EdgeLinkHalfWidth,
            MaxGX: centerGX + EdgeLinkHalfWidth,
            MinGY: gy,
            MaxGY: gy,
            Label: label);

    private static EdgeLink Vertical(
        string zoneA,
        string zoneB,
        float gx,
        float centerGY,
        string label) =>
        new(
            zoneA,
            zoneB,
            MinGX: gx,
            MaxGX: gx,
            MinGY: centerGY - EdgeLinkHalfWidth,
            MaxGY: centerGY + EdgeLinkHalfWidth,
            Label: label);

    public static IReadOnlyList<ZonePlacement> All { get; } =
    [
        // --- Phase 1 clan triangle (DO NOT MOVE — Mars playtest / height bake locked) ---
        Clan(SacredValleyZoneCatalog.Ids.Floor, 0f, 0f),
        Clan(SacredValleyZoneCatalog.Ids.Wei, 0f, 160f),
        Clan(SacredValleyZoneCatalog.Ids.Li, 0f, -160f, flipScaleY: -1f),
        Clan(SacredValleyZoneCatalog.Ids.Kazan, -160f, 0f),

        // --- Phase 3: borders abut clan tips; schools sit beyond borders; festival north of Wei ---
        // Wei east tip (80,160) ← west face of Samara; Heaven's Glory north of Samara.
        Stub(SacredValleyZoneCatalog.Ids.BorderSamara, 120f, 160f),
        Stub(SacredValleyZoneCatalog.Ids.HeavensGlory, 120f, 240f),

        // Wei west tip (-80,160) ← east face of Yoma; Fallen Leaf north of Yoma.
        Stub(SacredValleyZoneCatalog.Ids.BorderYoma, -120f, 160f),
        Stub(SacredValleyZoneCatalog.Ids.FallenLeaf, -120f, 240f),

        // Li south tip (0,-240) after FlipY ← north face of Greatfather; Holy Wind further south.
        Stub(SacredValleyZoneCatalog.Ids.BorderGreatfather, 0f, -280f),
        Stub(SacredValleyZoneCatalog.Ids.HolyWind, 0f, -360f),

        // Kazan north tip (-160,80) ← south face of Venture; Golden Sword north of Venture.
        // Placed further west so AABB does not overlap Yoma / Fallen Leaf.
        Stub(SacredValleyZoneCatalog.Ids.BorderVenture, -200f, 120f),
        Stub(SacredValleyZoneCatalog.Ids.GoldenSword, -200f, 200f),

        // Wei north tip (0,240) ← south face of Festival (Wei-hosted grounds).
        // Floor↔Festival remains graph/hub-connected (NE spur too far for one stub pad).
        Stub(SacredValleyZoneCatalog.Ids.SevenYearFestival, 0f, 280f),

        // Legacy basin east of Floor (additive; does not touch clan triangle edges).
        Stub(SacredValleyZoneCatalog.Ids.Center, 120f, 0f),
    ];

    private static readonly Dictionary<string, ZonePlacement> ById =
        All.ToDictionary(p => p.ZoneId, StringComparer.OrdinalIgnoreCase);

    /// <summary>Phase-1 clan triangle abutments only (Wei/Floor/Li/Kazan).</summary>
    public static IReadOnlyList<EdgeLink> ClanTriangleEdges { get; } =
    [
        Horizontal(
            SacredValleyZoneCatalog.Ids.Wei,
            SacredValleyZoneCatalog.Ids.Floor,
            gy: 80f,
            centerGX: 0f,
            label: "Wei-Floor"),
        Horizontal(
            SacredValleyZoneCatalog.Ids.Li,
            SacredValleyZoneCatalog.Ids.Floor,
            gy: -80f,
            centerGX: 0f,
            label: "Li-Floor"),
        Vertical(
            SacredValleyZoneCatalog.Ids.Kazan,
            SacredValleyZoneCatalog.Ids.Floor,
            gx: -80f,
            centerGY: 0f,
            label: "Kazan-Floor"),
    ];

    /// <summary>Phase-3 border / school / festival abutments (additive; clan edges unchanged).</summary>
    public static IReadOnlyList<EdgeLink> RestOfValleyEdges { get; } =
    [
        Vertical(
            SacredValleyZoneCatalog.Ids.Wei,
            SacredValleyZoneCatalog.Ids.BorderSamara,
            gx: 80f,
            centerGY: 160f,
            label: "Wei-Samara"),
        Horizontal(
            SacredValleyZoneCatalog.Ids.BorderSamara,
            SacredValleyZoneCatalog.Ids.HeavensGlory,
            gy: 200f,
            centerGX: 120f,
            label: "Samara-HeavensGlory"),

        Vertical(
            SacredValleyZoneCatalog.Ids.Wei,
            SacredValleyZoneCatalog.Ids.BorderYoma,
            gx: -80f,
            centerGY: 160f,
            label: "Wei-Yoma"),
        Horizontal(
            SacredValleyZoneCatalog.Ids.BorderYoma,
            SacredValleyZoneCatalog.Ids.FallenLeaf,
            gy: 200f,
            centerGX: -120f,
            label: "Yoma-FallenLeaf"),

        Horizontal(
            SacredValleyZoneCatalog.Ids.Li,
            SacredValleyZoneCatalog.Ids.BorderGreatfather,
            gy: -240f,
            centerGX: 0f,
            label: "Li-Greatfather"),
        Horizontal(
            SacredValleyZoneCatalog.Ids.BorderGreatfather,
            SacredValleyZoneCatalog.Ids.HolyWind,
            gy: -320f,
            centerGX: 0f,
            label: "Greatfather-HolyWind"),

        Horizontal(
            SacredValleyZoneCatalog.Ids.Kazan,
            SacredValleyZoneCatalog.Ids.BorderVenture,
            gy: 80f,
            centerGX: -200f,
            label: "Kazan-Venture"),
        Horizontal(
            SacredValleyZoneCatalog.Ids.BorderVenture,
            SacredValleyZoneCatalog.Ids.GoldenSword,
            gy: 160f,
            centerGX: -200f,
            label: "Venture-GoldenSword"),

        Horizontal(
            SacredValleyZoneCatalog.Ids.Wei,
            SacredValleyZoneCatalog.Ids.SevenYearFestival,
            gy: 240f,
            centerGX: 0f,
            label: "Wei-Festival"),

        Vertical(
            SacredValleyZoneCatalog.Ids.Floor,
            SacredValleyZoneCatalog.Ids.Center,
            gx: 80f,
            centerGY: 0f,
            label: "Floor-Center"),
    ];

    /// <summary>All walkable abutments used by silent membership + height bake + admin map.</summary>
    public static IReadOnlyList<EdgeLink> AllEdges { get; } =
        ClanTriangleEdges.Concat(RestOfValleyEdges).ToArray();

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

    /// <summary>True when two placements share a recorded EdgeLink (may touch AABBs).</summary>
    public static bool AreEdgeLinked(string zoneA, string zoneB)
    {
        foreach (var link in AllEdges)
        {
            var ab =
                string.Equals(link.ZoneA, zoneA, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(link.ZoneB, zoneB, StringComparison.OrdinalIgnoreCase);
            var ba =
                string.Equals(link.ZoneB, zoneA, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(link.ZoneA, zoneB, StringComparison.OrdinalIgnoreCase);
            if (ab || ba)
            {
                return true;
            }
        }

        return false;
    }
}
