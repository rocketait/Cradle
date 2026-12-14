using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Places a zone's authored (local) tile/terrain into the continuous global XY lattice.
/// FlipScaleX/Y are ±1; Li uses FlipScaleY = -1 so its south tip abuts Floor's south tip.
/// Ownership is a local polygon when <see cref="LocalPolygon"/> has ≥3 verts; otherwise the AABB.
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
    float LocalMaxY,
    IReadOnlyList<(float X, float Y)>? LocalPolygon = null)
{
    public float ToGlobalX(float localX) => OriginGX + FlipScaleX * localX;

    public float ToGlobalY(float localY) => OriginGY + FlipScaleY * localY;

    public float ToLocalX(float globalX) => FlipScaleX * (globalX - OriginGX);

    public float ToLocalY(float globalY) => FlipScaleY * (globalY - OriginGY);

    public int ToGlobalTileX(int localTileX) =>
        (int)MathF.Floor(ToGlobalX(localTileX) + (FlipScaleX < 0f ? -1e-4f : 0f));

    public int ToGlobalTileY(int localTileY) =>
        (int)MathF.Floor(ToGlobalY(localTileY) + (FlipScaleY < 0f ? -1e-4f : 0f));

    public bool HasPolygon => LocalPolygon is { Count: >= 3 };

    public bool ContainsLocal(float localX, float localY)
    {
        if (HasPolygon)
        {
            // Quick AABB reject, then PIP.
            if (localX < LocalMinX || localX > LocalMaxX ||
                localY < LocalMinY || localY > LocalMaxY)
            {
                return false;
            }

            return PolygonMath.Contains(LocalPolygon, localX, localY);
        }

        return localX >= LocalMinX && localX <= LocalMaxX &&
               localY >= LocalMinY && localY <= LocalMaxY;
    }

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

    /// <summary>Global-space polygon ring (same winding as local). Empty when rect-only.</summary>
    public IReadOnlyList<(float X, float Y)> GlobalPolygon
    {
        get
        {
            if (!HasPolygon)
            {
                var (minX, minY, maxX, maxY) = GlobalAabb;
                return
                [
                    (minX, minY),
                    (maxX, minY),
                    (maxX, maxY),
                    (minX, maxY)
                ];
            }

            var ring = new (float X, float Y)[LocalPolygon!.Count];
            for (var i = 0; i < LocalPolygon.Count; i++)
            {
                var (lx, ly) = LocalPolygon[i];
                ring[i] = (ToGlobalX(lx), ToGlobalY(ly));
            }

            return ring;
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
/// Clan triangle origins stay frozen; shapes are non-rectangular polygons that fill former AABB voids.
/// Mountains (separate seed) form the real impassable borders — not invisible AABB walls.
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

    private static ZonePlacement Shaped(
        string zoneId,
        float originGX,
        float originGY,
        float flipScaleX,
        float flipScaleY,
        params (float X, float Y)[] localPolygon)
    {
        var (minX, minY, maxX, maxY) = PolygonMath.Bounds(localPolygon);
        return new ZonePlacement(
            zoneId,
            originGX,
            originGY,
            flipScaleX,
            flipScaleY,
            minX,
            minY,
            maxX,
            maxY,
            localPolygon);
    }

    private static EdgeLink Horizontal(
        string zoneA,
        string zoneB,
        float gy,
        float centerGX,
        string label,
        float halfWidth = EdgeLinkHalfWidth) =>
        new(
            zoneA,
            zoneB,
            MinGX: centerGX - halfWidth,
            MaxGX: centerGX + halfWidth,
            MinGY: gy,
            MaxGY: gy,
            Label: label);

    private static EdgeLink Vertical(
        string zoneA,
        string zoneB,
        float gx,
        float centerGY,
        string label,
        float halfWidth = EdgeLinkHalfWidth) =>
        new(
            zoneA,
            zoneB,
            MinGX: gx,
            MaxGX: gx,
            MinGY: centerGY - halfWidth,
            MaxGY: centerGY + halfWidth,
            Label: label);

    public static IReadOnlyList<ZonePlacement> All { get; } =
    [
        // --- Clan triangle origins frozen; polygons fill diagonal voids ---
        // Floor: crossroads hub + NE/NW lobes into former voids toward Samara/Yoma south faces.
        Shaped(
            SacredValleyZoneCatalog.Ids.Floor, 0f, 0f, 1f, 1f,
            (-80f, -80f),
            (80f, -80f),
            (80f, 80f),
            (110f, 80f),
            (110f, 120f),
            (40f, 120f),
            (40f, 80f),
            (-40f, 80f),
            (-40f, 120f),
            (-110f, 120f),
            (-110f, 80f),
            (-80f, 80f)),

        // Wei: clan square + north shoulders toward Festival (borders own east/west pads).
        Shaped(
            SacredValleyZoneCatalog.Ids.Wei, 0f, 160f, 1f, 1f,
            (-80f, -80f),
            (80f, -80f),
            (80f, 80f),
            (40f, 80f),
            (40f, 110f),
            (-40f, 110f),
            (-40f, 80f),
            (-80f, 80f)),

        // Li (FlipY): south tip toward Greatfather; west shoulder toward Venture approach.
        Shaped(
            SacredValleyZoneCatalog.Ids.Li, 0f, -160f, 1f, -1f,
            (-80f, -80f),
            (80f, -80f),
            (80f, 80f),
            (40f, 80f),
            (40f, 110f),
            (-40f, 110f),
            (-40f, 80f),
            (-80f, 80f),
            (-80f, 40f),
            (-110f, 40f),
            (-110f, -40f),
            (-80f, -40f)),

        // Kazan: west clan + north lobe toward Venture.
        Shaped(
            SacredValleyZoneCatalog.Ids.Kazan, -160f, 0f, 1f, 1f,
            (-80f, -80f),
            (80f, -80f),
            (80f, 80f),
            (40f, 80f),
            (40f, 110f),
            (-40f, 110f),
            (-40f, 80f),
            (-80f, 80f)),

        // --- Borders: irregular pads filling toward clan tips + school approaches ---
        Shaped(
            SacredValleyZoneCatalog.Ids.BorderSamara, 120f, 160f, 1f, 1f,
            (-50f, -60f),
            (50f, -40f),
            (50f, 40f),
            (-40f, 50f),
            (-50f, 20f),
            (-50f, -20f)),

        Shaped(
            SacredValleyZoneCatalog.Ids.HeavensGlory, 120f, 240f, 1f, 1f,
            // Mountain school bowl — stay east of Wei (gx≥88); south neck toward Samara.
            (-32f, -20f),
            (-14f, -50f),
            (18f, -50f),
            (48f, -20f),
            (48f, 45f),
            (20f, 55f),
            (-14f, 55f),
            (-32f, 45f)),

        Shaped(
            SacredValleyZoneCatalog.Ids.BorderYoma, -120f, 160f, 1f, 1f,
            // Keep west edge clear of Venture (Venture sits further west).
            (-35f, -40f),
            (50f, -60f),
            (50f, 20f),
            (40f, 50f),
            (-35f, 40f)),

        Shaped(
            SacredValleyZoneCatalog.Ids.FallenLeaf, -120f, 240f, 1f, 1f,
            // Stay west of Wei (gx≤-88) and east of Golden Sword (gx≥-150).
            (-28f, -20f),
            (-14f, -50f),
            (14f, -50f),
            (32f, -20f),
            (32f, 45f),
            (14f, 55f),
            (-14f, 55f),
            (-28f, 45f)),

        Shaped(
            SacredValleyZoneCatalog.Ids.BorderGreatfather, 0f, -280f, 1f, 1f,
            (-45f, -40f),
            (45f, -40f),
            (50f, 20f),
            (40f, 55f),
            (-40f, 55f),
            (-50f, 20f)),

        Shaped(
            SacredValleyZoneCatalog.Ids.HolyWind, 0f, -360f, 1f, 1f,
            (-48f, -20f),
            (-18f, -50f),
            (18f, -50f),
            (48f, -20f),
            (48f, 45f),
            (20f, 55f),
            (-20f, 55f),
            (-48f, 45f)),

        Shaped(
            SacredValleyZoneCatalog.Ids.BorderVenture, -200f, 120f, 1f, 1f,
            // East edge stops short of Yoma (global x ≲ -170).
            (-45f, -50f),
            (30f, -55f),
            (30f, 40f),
            (-40f, 50f),
            (-50f, 20f)),

        Shaped(
            SacredValleyZoneCatalog.Ids.GoldenSword, -200f, 200f, 1f, 1f,
            // Stay west of Fallen Leaf / Yoma (gx≤-170).
            (-48f, -20f),
            (-18f, -50f),
            (14f, -50f),
            (28f, -20f),
            (28f, 45f),
            (14f, 55f),
            (-20f, 55f),
            (-48f, 45f)),

        // Festival: wider south shoulders so Wei north road / procession stays inside ownership.
        Shaped(
            SacredValleyZoneCatalog.Ids.SevenYearFestival, 0f, 280f, 1f, 1f,
            (-50f, -50f),
            (50f, -50f),
            (55f, -10f),
            (45f, 45f),
            (-45f, 45f),
            (-55f, -10f)),

        // Center: north/west lobes fill former Floor–Center diagonal voids.
        Shaped(
            SacredValleyZoneCatalog.Ids.Center, 120f, 0f, 1f, 1f,
            (-40f, -40f),
            (40f, -40f),
            (40f, 40f),
            (10f, 70f),
            (-40f, 70f),
            (-55f, 40f),
            (-55f, -20f)),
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
            label: "Wei-Festival",
            halfWidth: 18f),

        // Floor NE lobe meets Samara south — silent membership for the filled void trail.
        Horizontal(
            SacredValleyZoneCatalog.Ids.Floor,
            SacredValleyZoneCatalog.Ids.BorderSamara,
            gy: 120f,
            centerGX: 95f,
            label: "Floor-Samara",
            halfWidth: 14f),

        Horizontal(
            SacredValleyZoneCatalog.Ids.Floor,
            SacredValleyZoneCatalog.Ids.BorderYoma,
            gy: 120f,
            centerGX: -95f,
            label: "Floor-Yoma",
            halfWidth: 14f),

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
