using Game.Core.Models;
using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Sacred Valley road network: within-zone StoneFloor corridors, named Signposts,
/// sparse roadside flora/fauna, and traveling NPCs (no new corridor zones).
/// Seed once via <c>SacredValleyPathNetworkV1Seeded</c> — additive; clears natural props
/// only on corridor cells so Wei forest density stays net-conscious.
/// </summary>
public static class SacredValleyPathNetworkCatalog
{
    public const string SeedFlag = "SacredValleyPathNetworkV1Seeded";

    /// <summary>Stable sign text keyed by zone + tile for client inspect / HUD.</summary>
    public sealed record PathSignDefinition(
        string ZoneId,
        int TileX,
        int TileY,
        string Text);

    /// <summary>
    /// Road sign texts — source of truth for inspect labels.
    /// Client mirrors these keys as <c>zoneId:x,y</c>.
    /// </summary>
    public static IReadOnlyList<PathSignDefinition> Signs { get; } =
    [
        // Signposts sit ONE tile off the road so they don't collide with StoneFloor cells.
        // Wei — north gate / Festival & Floor
        new(SacredValleyZoneCatalog.Ids.Wei, 1, 15, "← Wei Clan · Festival grounds & Valley Floor →"),
        new(SacredValleyZoneCatalog.Ids.Wei, 12, 1, "→ Samara Border · Heaven's Glory"),
        new(SacredValleyZoneCatalog.Ids.Wei, -12, 1, "→ Yoma Border · Fallen Leaf"),
        new(SacredValleyZoneCatalog.Ids.Wei, 1, -12, "→ Valley Floor crossroads"),

        // Li — south gate approach (Dragon River / Floor / Holy Wind)
        new(SacredValleyZoneCatalog.Ids.Li, 2, -15, "← Li Clan gate · Valley Floor & Holy Wind →"),
        new(SacredValleyZoneCatalog.Ids.Li, 1, 12, "→ Greatfather Border · Holy Wind Heights"),
        new(SacredValleyZoneCatalog.Ids.Li, -12, 1, "→ Venture Border · Kazan mines"),

        // Kazan — Venture road north of adit plaza
        new(SacredValleyZoneCatalog.Ids.Kazan, 1, 12, "← Kazan adit · Venture Border & Valley Floor →"),
        new(SacredValleyZoneCatalog.Ids.Kazan, 8, 1, "→ Valley Floor · Golden Sword Peak"),
        new(SacredValleyZoneCatalog.Ids.Kazan, -3, 2, "← Main adit · Heartstone & forge"),

        // Floor triangle hub
        new(SacredValleyZoneCatalog.Ids.Floor, 1, 10, "→ Wei Clan Lands · Festival grounds"),
        new(SacredValleyZoneCatalog.Ids.Floor, 1, -10, "→ Li Clan Lands · Dragon River"),
        new(SacredValleyZoneCatalog.Ids.Floor, -10, 1, "→ Kazan Mines · Mount Venture"),
        new(SacredValleyZoneCatalog.Ids.Floor, 10, 1, "→ Samara / Yoma borders"),
        new(SacredValleyZoneCatalog.Ids.Floor, 1, 1, "Valley Floor Crossroads — Wei · Li · Kazan"),

        // Festival
        new(SacredValleyZoneCatalog.Ids.SevenYearFestival, 8, 1, "→ Wei Clan Lands"),
        new(SacredValleyZoneCatalog.Ids.SevenYearFestival, 1, -14, "→ Valley Floor"),

        // Borders
        new(SacredValleyZoneCatalog.Ids.BorderYoma, 1, -8, "Yoma Border — Wei ↔ Fallen Leaf"),
        new(SacredValleyZoneCatalog.Ids.BorderSamara, 1, -8, "Samara Border — Wei ↔ Heaven's Glory"),
        new(SacredValleyZoneCatalog.Ids.BorderGreatfather, 1, 8, "Greatfather Border — Li ↔ Holy Wind"),
        new(SacredValleyZoneCatalog.Ids.BorderVenture, 1, 8, "Venture Border — Kazan ↔ Golden Sword · Li link"),

        // Schools (closest-clan approaches)
        new(SacredValleyZoneCatalog.Ids.FallenLeaf, 1, -8, "← Fallen Leaf · Yoma Border → Wei"),
        new(SacredValleyZoneCatalog.Ids.HeavensGlory, 1, -8, "← Heaven's Glory · Samara Border → Wei"),
        new(SacredValleyZoneCatalog.Ids.HolyWind, 1, -8, "← Holy Wind · Greatfather Border → Li"),
        new(SacredValleyZoneCatalog.Ids.GoldenSword, 1, -8, "← Golden Sword · Venture Border → Kazan")
    ];

    public static string? TryGetSignText(string? zoneId, int tileX, int tileY)
    {
        if (string.IsNullOrWhiteSpace(zoneId))
        {
            return null;
        }

        return Signs.FirstOrDefault(s =>
            string.Equals(s.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase) &&
            s.TileX == tileX &&
            s.TileY == tileY)?.Text;
    }

    /// <summary>All path/road/sign/flora tiles keyed for seeding (additive per zone).</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<WorldTile>> BuildAllTilesByZone()
    {
        var map = new Dictionary<string, List<WorldTile>>(StringComparer.OrdinalIgnoreCase);
        void Add(string zoneId, IEnumerable<WorldTile> tiles)
        {
            if (!map.TryGetValue(zoneId, out var list))
            {
                list = [];
                map[zoneId] = list;
            }

            list.AddRange(tiles);
        }

        Add(SacredValleyZoneCatalog.Ids.Wei, BuildWeiRoads());
        Add(SacredValleyZoneCatalog.Ids.Li, BuildLiRoads());
        Add(SacredValleyZoneCatalog.Ids.Kazan, BuildKazanRoads());
        Add(SacredValleyZoneCatalog.Ids.Floor, BuildFloorCrossroads());
        Add(SacredValleyZoneCatalog.Ids.SevenYearFestival, BuildFestivalRoads());
        Add(SacredValleyZoneCatalog.Ids.BorderYoma, BuildBorderApproaches(SacredValleyZoneCatalog.Ids.BorderYoma));
        Add(SacredValleyZoneCatalog.Ids.BorderSamara, BuildBorderApproaches(SacredValleyZoneCatalog.Ids.BorderSamara));
        Add(SacredValleyZoneCatalog.Ids.BorderGreatfather, BuildBorderApproaches(SacredValleyZoneCatalog.Ids.BorderGreatfather));
        Add(SacredValleyZoneCatalog.Ids.BorderVenture, BuildBorderApproaches(SacredValleyZoneCatalog.Ids.BorderVenture));
        Add(SacredValleyZoneCatalog.Ids.FallenLeaf, BuildSchoolApproach(SacredValleyZoneCatalog.Ids.FallenLeaf));
        Add(SacredValleyZoneCatalog.Ids.HeavensGlory, BuildSchoolApproach(SacredValleyZoneCatalog.Ids.HeavensGlory));
        Add(SacredValleyZoneCatalog.Ids.HolyWind, BuildSchoolApproach(SacredValleyZoneCatalog.Ids.HolyWind));
        Add(SacredValleyZoneCatalog.Ids.GoldenSword, BuildSchoolApproach(SacredValleyZoneCatalog.Ids.GoldenSword));

        // Signs + sparse roadside interest last (skip occupied XY).
        foreach (var sign in Signs)
        {
            Add(sign.ZoneId, [MakeProp(sign.ZoneId, sign.TileX, sign.TileY, WorldTileTypes.Signpost)]);
        }

        Add(SacredValleyZoneCatalog.Ids.Floor, BuildRoadsideFlora(SacredValleyZoneCatalog.Ids.Floor, density: 0.55f));
        Add(SacredValleyZoneCatalog.Ids.BorderYoma, BuildRoadsideFlora(SacredValleyZoneCatalog.Ids.BorderYoma, density: 0.7f));
        Add(SacredValleyZoneCatalog.Ids.BorderSamara, BuildRoadsideFlora(SacredValleyZoneCatalog.Ids.BorderSamara, density: 0.7f));
        Add(SacredValleyZoneCatalog.Ids.BorderGreatfather, BuildRoadsideFlora(SacredValleyZoneCatalog.Ids.BorderGreatfather, density: 0.75f));
        Add(SacredValleyZoneCatalog.Ids.BorderVenture, BuildRoadsideFlora(SacredValleyZoneCatalog.Ids.BorderVenture, density: 0.65f));
        // Clan hearts: very sparse (net care near Wei — no extra forest ring).
        Add(SacredValleyZoneCatalog.Ids.Wei, BuildRoadsideFlora(SacredValleyZoneCatalog.Ids.Wei, density: 0.2f, outerOnly: true));
        Add(SacredValleyZoneCatalog.Ids.Li, BuildRoadsideFlora(SacredValleyZoneCatalog.Ids.Li, density: 0.35f, outerOnly: true));
        Add(SacredValleyZoneCatalog.Ids.Kazan, BuildRoadsideFlora(SacredValleyZoneCatalog.Ids.Kazan, density: 0.3f, outerOnly: true));

        return map.ToDictionary(
            kv => kv.Key,
            kv => (IReadOnlyList<WorldTile>)DedupCells(kv.Value),
            StringComparer.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<WorldTile> BuildAllTiles() =>
        BuildAllTilesByZone().SelectMany(kv => kv.Value).ToArray();

    /// <summary>XY cells that should clear natural props before road floors land (Wei corridors).</summary>
    public static IReadOnlyList<(string ZoneId, int X, int Y)> CorridorClearCells()
    {
        var cells = new HashSet<(string, int, int)>();
        foreach (var (zoneId, tiles) in BuildAllTilesByZone())
        {
            foreach (var t in tiles)
            {
                if (WorldTileTypes.IsFloor(t.TileType) || t.TileType == WorldTileTypes.Signpost)
                {
                    cells.Add((zoneId, t.TileX, t.TileY));
                }
            }
        }

        return cells.ToArray();
    }

    // --- Clan roads ---

    private static IReadOnlyList<WorldTile> BuildWeiRoads()
    {
        var list = new List<WorldTile>();
        const string zone = SacredValleyZoneCatalog.Ids.Wei;
        // Extend north approach beyond existing (0,10..14) toward Festival/Floor travel.
        Line(list, zone, 0, 15, 0, 20);
        // Cardinal spokes past the ring (ring=7) — thin 1-wide, no forest densify.
        Line(list, zone, 0, -8, 0, -16);
        Line(list, zone, 8, 0, 16, 0);
        Line(list, zone, -8, 0, -16, 0);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildLiRoads()
    {
        var list = new List<WorldTile>();
        const string zone = SacredValleyZoneCatalog.Ids.Li;
        // Extend south gate approach past y=-14 toward Floor / Greatfather.
        Line(list, zone, 0, -15, 0, -20);
        Line(list, zone, -1, -15, -1, -18);
        Line(list, zone, 1, -15, 1, -18);
        // North toward Holy Wind / Greatfather border travel.
        Line(list, zone, 0, 11, 0, 18);
        // West toward Venture / Kazan link.
        Line(list, zone, -11, 0, -18, 0);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildKazanRoads()
    {
        var list = new List<WorldTile>();
        const string zone = SacredValleyZoneCatalog.Ids.Kazan;
        // Extend Venture road north of gate watch dugout (0,7..9).
        Line(list, zone, 0, 10, 0, 18);
        // East toward Floor / Golden Sword travel.
        Line(list, zone, 4, 0, 14, 0);
        // Short south spur from plaza training niches.
        Line(list, zone, 0, -4, 0, -10);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildFloorCrossroads()
    {
        var list = new List<WorldTile>();
        const string zone = SacredValleyZoneCatalog.Ids.Floor;
        // Cardinal triangle hub: Wei N, Li S, Kazan W, borders E.
        Line(list, zone, 0, 1, 0, 14);
        Line(list, zone, 0, -1, 0, -14);
        Line(list, zone, -1, 0, -14, 0);
        Line(list, zone, 1, 0, 14, 0);
        // Soft triangle diagonals (Wei–Li–Kazan visual links).
        Diag(list, zone, 2, 2, 8, 8);
        Diag(list, zone, -2, 2, -8, 8);
        Diag(list, zone, -2, -2, -8, -8);
        Diag(list, zone, 2, -2, 8, -8);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildFestivalRoads()
    {
        var list = new List<WorldTile>();
        const string zone = SacredValleyZoneCatalog.Ids.SevenYearFestival;
        // Extend east Wei procession and south Floor plaza path.
        Line(list, zone, 10, 0, 16, 0);
        Line(list, zone, 0, -13, 0, -18);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildBorderApproaches(string zoneId)
    {
        var list = new List<WorldTile>();
        // From spawn toward each cardinal gate (border arenas already open gates).
        Line(list, zoneId, 0, 1, 0, 7);
        Line(list, zoneId, 0, -1, 0, -9);
        Line(list, zoneId, 1, 0, 7, 0);
        Line(list, zoneId, -1, 0, -7, 0);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildSchoolApproach(string zoneId)
    {
        var list = new List<WorldTile>();
        // Courtyard → south exit toward connected border/clan.
        Line(list, zoneId, 0, 1, 0, 4);
        Line(list, zoneId, 0, -1, 0, -10);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildRoadsideFlora(string zoneId, float density, bool outerOnly = false)
    {
        var list = new List<WorldTile>();
        var rng = new Random(HashCode.Combine(zoneId, 0x51A7));
        // Hand-picked roadside spots — sparse, never a second Wei forest ring.
        (int X, int Y, string Type)[] spots =
        [
            (3, 6, WorldTileTypes.Herb), (5, 4, WorldTileTypes.Flower), (-4, 7, WorldTileTypes.Bush),
            (6, -3, WorldTileTypes.Sapling), (-6, -5, WorldTileTypes.Herb), (4, -7, WorldTileTypes.Flower),
            (-5, 3, WorldTileTypes.Vine), (7, 1, WorldTileTypes.Bush), (-7, -2, WorldTileTypes.Herb),
            (2, 11, WorldTileTypes.Flower), (-3, 12, WorldTileTypes.Bush), (3, -12, WorldTileTypes.Herb),
            (-2, -13, WorldTileTypes.Flower), (11, 2, WorldTileTypes.Sapling), (-11, -1, WorldTileTypes.Bush),
            (9, 5, WorldTileTypes.Herb), (-9, 6, WorldTileTypes.Flower), (8, -6, WorldTileTypes.Vine),
            (-8, -8, WorldTileTypes.Herb), (12, -4, WorldTileTypes.Bush)
        ];

        foreach (var (x, y, type) in spots)
        {
            if (outerOnly && Math.Max(Math.Abs(x), Math.Abs(y)) < 10)
            {
                continue;
            }

            if (rng.NextDouble() > density)
            {
                continue;
            }

            list.Add(MakeProp(zoneId, x, y, type));
        }

        // Harder borders get occasional thornvine / sword bramble farther out.
        if (zoneId.Contains("Border", StringComparison.OrdinalIgnoreCase) && density >= 0.65f)
        {
            list.Add(MakeProp(zoneId, 5, 6, WorldTileTypes.Thornvine));
            list.Add(MakeProp(zoneId, -6, -7, WorldTileTypes.SwordBramble));
        }

        return list;
    }

    // --- Travelers & wildlife ---

    public static readonly Guid FloorCourierId = Guid.Parse("a4000001-0000-4000-8000-000000000001");
    public static readonly Guid WeiRoadPeddlerId = Guid.Parse("a4000001-0000-4000-8000-000000000002");
    public static readonly Guid LiRiverRunnerId = Guid.Parse("a4000001-0000-4000-8000-000000000003");
    public static readonly Guid KazanOreHaulerId = Guid.Parse("a4000001-0000-4000-8000-000000000004");
    public static readonly Guid VentureWayfarerId = Guid.Parse("a4000001-0000-4000-8000-000000000005");
    public static readonly Guid FestivalHeraldId = Guid.Parse("a4000001-0000-4000-8000-000000000006");

    public const string FloorCourierTemplate = "path-courier-floor";
    public const string WeiRoadPeddlerTemplate = "path-peddler-wei";
    public const string LiRiverRunnerTemplate = "path-runner-li";
    public const string KazanOreHaulerTemplate = "path-hauler-kazan";
    public const string VentureWayfarerTemplate = "path-wayfarer-venture";
    public const string FestivalHeraldTemplate = "path-herald-festival";

    /// <summary>
    /// Traveling NPCs that walk road waypoints within a zone (no cross-zone teleport).
    /// Some offer deliver quests between towns.
    /// </summary>
    public static IReadOnlyList<NpcDefinition> BuildTravelers()
    {
        var floor = SacredValleyZoneCatalog.Ids.Floor;
        var wei = SacredValleyZoneCatalog.Ids.Wei;
        var li = SacredValleyZoneCatalog.Ids.Li;
        var kazan = SacredValleyZoneCatalog.Ids.Kazan;
        var venture = SacredValleyZoneCatalog.Ids.BorderVenture;
        var festival = SacredValleyZoneCatalog.Ids.SevenYearFestival;

        return
        [
            Traveler(
                FloorCourierId, FloorCourierTemplate, "Courier Hesh",
                floor, homeX: 0f, homeY: 0f,
                dayX: 0f, dayY: 10f, duskX: 0f, duskY: -10f,
                "#fcd34d", "📨",
                "Roads meet here — Wei north, Li south, Kazan west. I run parcels; fetch trail bread if you want work.",
                quests: [QuestCatalog.PathTrailBreadId]),
            Traveler(
                WeiRoadPeddlerId, WeiRoadPeddlerTemplate, "Peddler Nira",
                wei, homeX: 0f, homeY: 16f,
                dayX: 0f, dayY: 12f, duskX: 10f, duskY: 0f,
                "#e9d5ff", "🎒",
                "Between Wei and the Floor — fox-tail ribbons cheap, news cheaper. Need Orus fruit for the Festival stalls?",
                quests: [QuestCatalog.PathFestivalFruitId]),
            Traveler(
                LiRiverRunnerId, LiRiverRunnerTemplate, "Runner Solla",
                li, homeX: 0f, homeY: -16f,
                dayX: 0f, dayY: -12f, duskX: -10f, duskY: 0f,
                "#86efac", "🏃",
                "South gate to the Floor — venom roads run wet. Bring Plant Fiber and I'll tip you toward Holy Wind.",
                quests: [QuestCatalog.PathRiverFiberId]),
            Traveler(
                KazanOreHaulerId, KazanOreHaulerTemplate, "Hauler Gorr",
                kazan, homeX: 0f, homeY: 14f,
                dayX: 0f, dayY: 11f, duskX: 8f, duskY: 0f,
                "#a8a29e", "🪨",
                "Venture road out of the adit. Rough Stone for the Floor smithies — pay in scales.",
                quests: [QuestCatalog.PathOreParcelId]),
            Traveler(
                VentureWayfarerId, VentureWayfarerTemplate, "Wayfarer Kett",
                venture, homeX: 0f, homeY: 0f,
                dayX: 0f, dayY: 6f, duskX: 6f, duskY: 0f,
                "#fca5a5", "🗺",
                "Venture Border — Kazan, Golden Sword, and a Li spur. Beasts get meaner off the clan roads.",
                quests: [QuestCatalog.PathBorderSalveId]),
            Traveler(
                FestivalHeraldId, FestivalHeraldTemplate, "Herald Venn",
                festival, homeX: 10f, homeY: 0f,
                dayX: 12f, dayY: 0f, duskX: 0f, duskY: -14f,
                "#fde68a", "📯",
                "Festival gates open year-round. Walk the Wei road east, Floor road south — compete when the drums call.",
                quests: [])
        ];
    }

    public static IReadOnlyList<NpcDefinition> BuildPathWildlife() =>
        SacredBeastCatalog.BuildPathNetworkWildlife();

    // --- tile helpers ---

    private static void Line(List<WorldTile> list, string zoneId, int x0, int y0, int x1, int y1)
    {
        var dx = Math.Sign(x1 - x0);
        var dy = Math.Sign(y1 - y0);
        var x = x0;
        var y = y0;
        var guard = 0;
        while (true)
        {
            list.Add(MakeFloor(zoneId, x, y));
            if (x == x1 && y == y1)
            {
                break;
            }

            if (dx != 0)
            {
                x += dx;
            }

            if (dy != 0)
            {
                y += dy;
            }

            if (++guard > 64)
            {
                break;
            }
        }
    }

    private static void Diag(List<WorldTile> list, string zoneId, int x0, int y0, int x1, int y1)
    {
        var steps = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0));
        for (var i = 0; i <= steps; i++)
        {
            var x = x0 + (int)MathF.Round((x1 - x0) * (i / (float)steps));
            var y = y0 + (int)MathF.Round((y1 - y0) * (i / (float)steps));
            list.Add(MakeFloor(zoneId, x, y));
        }
    }

    private static WorldTile MakeFloor(string zoneId, int x, int y)
    {
        var ground = TerrainHeightmap.EvaluateBaseZ(zoneId, x + 0.5f, y + 0.5f);
        // Prefer flat Z0 pads where villages sculpted them; else ground to heightfield.
        var z = WorldTileTypes.SnapZ(MathF.Abs(ground) < 0.35f ? 0f : ground);
        var maxHp = WorldTileTypes.GetDefaultMaxHealth(WorldTileTypes.StoneFloor);
        return new WorldTile
        {
            Id = Guid.NewGuid(),
            ZoneId = zoneId,
            TileX = x,
            TileY = y,
            Z = z,
            TileType = WorldTileTypes.StoneFloor,
            Health = maxHp,
            MaxHealth = maxHp,
            UpdatedAt = DateTime.UtcNow
        };
    }

    private static WorldTile MakeProp(string zoneId, int x, int y, string type)
    {
        var ground = TerrainHeightmap.EvaluateBaseZ(zoneId, x + 0.5f, y + 0.5f);
        var z = WorldTileTypes.SnapZ(WorldTileTypes.ResolveGroundedPropZ(type, 0f, ground));
        var maxHp = WorldTileTypes.GetDefaultMaxHealth(type);
        return new WorldTile
        {
            Id = Guid.NewGuid(),
            ZoneId = zoneId,
            TileX = x,
            TileY = y,
            Z = z,
            TileType = type,
            Health = maxHp,
            MaxHealth = maxHp,
            UpdatedAt = DateTime.UtcNow
        };
    }

    private static List<WorldTile> DedupCells(List<WorldTile> tiles)
    {
        var seen = new HashSet<(int X, int Y, int Z)>();
        var result = new List<WorldTile>(tiles.Count);
        // Prefer floors over props when both claim a cell at same Z.
        foreach (var t in tiles.OrderBy(t => WorldTileTypes.IsFloor(t.TileType) ? 0 : 1))
        {
            var key = (t.TileX, t.TileY, WorldTileTypes.ToZKey(t.Z));
            if (!seen.Add(key))
            {
                continue;
            }

            result.Add(t);
        }

        return result;
    }

    private static float GroundZ(string zoneId, float x, float y) =>
        MathF.Round(TerrainHeightmap.EvaluateBaseZ(zoneId, x, y), 3);

    private static NpcDefinition Traveler(
        Guid id,
        string templateId,
        string name,
        string zoneId,
        float homeX,
        float homeY,
        float dayX,
        float dayY,
        float duskX,
        float duskY,
        string color,
        string glyph,
        string greeting,
        IReadOnlyList<string>? quests = null)
    {
        var homeZ = GroundZ(zoneId, homeX, homeY);
        var dayZ = GroundZ(zoneId, dayX, dayY);
        var duskZ = GroundZ(zoneId, duskX, duskY);
        return new(
            Id: id,
            TemplateId: templateId,
            Name: name,
            Role: NpcRoles.Villager,
            ZoneId: zoneId,
            HomeX: homeX,
            HomeY: homeY,
            HomeZ: homeZ,
            MaxHealth: 70f,
            IsHostile: false,
            CanTalk: true,
            OffersShop: false,
            ShopId: null,
            OfferedQuestIds: quests ?? [],
            Schedule:
            [
                new NpcScheduleEntry(6f, 14f, NpcDutyKinds.Patrol, dayX, dayY, dayZ),
                new NpcScheduleEntry(14f, 22f, NpcDutyKinds.Patrol, duskX, duskY, duskZ),
                new NpcScheduleEntry(22f, 6f, NpcDutyKinds.Sleep, homeX, homeY, homeZ)
            ],
            Greeting: greeting,
            IconGlyph: glyph,
            ColorHex: color);
    }
}
