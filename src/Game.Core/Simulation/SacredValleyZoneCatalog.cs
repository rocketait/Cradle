using Game.Core.Models;
using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Sacred Valley playable zone kinds — clan home, school peak, or border skirmish connector.
/// </summary>
public enum SacredValleyZoneKind
{
    Basin = 0,
    Clan = 1,
    School = 2,
    Border = 3,
    /// <summary>All-clan gathering / competition grounds (Seven-Year Festival).</summary>
    Festival = 4
}

/// <summary>
/// Data-driven Sacred Valley zone definition (tiles + aura seeded at startup; travel wired separately).
/// Climb-first ceiling: these zones are the early-world absolute horizon.
/// </summary>
public sealed record SacredValleyZoneDefinition(
    string ZoneId,
    string DisplayName,
    SacredValleyZoneKind Kind,
    string Summary,
    string? AffiliationId,
    IReadOnlyList<string> PrimaryAuraAspects,
    IReadOnlyList<string> ConnectedZoneIds,
    float LandmarkScale);

/// <summary>
/// Catalog of Sacred Valley clan/school territories and border skirmish connectors.
/// Keeps <c>StartingValley_Center</c> as the default basin spawn; faction zones are siblings.
/// </summary>
public static class SacredValleyZoneCatalog
{
    public static class Ids
    {
        public const string Center = "StartingValley_Center";
        public const string Floor = "SacredValley_Floor";

        public const string Wei = "SacredValley_Wei";
        public const string Li = "SacredValley_Li";
        public const string Kazan = "SacredValley_Kazan";

        public const string HeavensGlory = "SacredValley_HeavensGlory";
        public const string GoldenSword = "SacredValley_GoldenSword";
        public const string FallenLeaf = "SacredValley_FallenLeaf";
        public const string HolyWind = "SacredValley_HolyWind";

        public const string BorderYoma = "SacredValley_Border_Yoma";
        public const string BorderSamara = "SacredValley_Border_Samara";
        public const string BorderGreatfather = "SacredValley_Border_Greatfather";
        public const string BorderVenture = "SacredValley_Border_Venture";

        /// <summary>Wei-hosted Seven-Year Festival grounds — open to all clans.</summary>
        public const string SevenYearFestival = "SacredValley_SevenYearFestival";
    }

    public static IReadOnlyList<SacredValleyZoneDefinition> All { get; } =
    [
        new(
            ZoneId: Ids.Center,
            DisplayName: "Sacred Valley Basin",
            Kind: SacredValleyZoneKind.Basin,
            Summary: "Central training basin (legacy StartingValley_Center). Neutral Foundation spawn.",
            AffiliationId: null,
            PrimaryAuraAspects: [AuraAspects.Fire, AuraAspects.Water, AuraAspects.Earth, AuraAspects.Wind, AuraAspects.Life, AuraAspects.Sword, AuraAspects.Force],
            ConnectedZoneIds: [Ids.Floor, Ids.Wei, Ids.Li],
            LandmarkScale: 1f),

        new(
            ZoneId: Ids.Floor,
            DisplayName: "Valley Floor Crossroads",
            Kind: SacredValleyZoneKind.Border,
            Summary: "Central basin connector where clan roads meet — open skirmish ground.",
            AffiliationId: null,
            PrimaryAuraAspects: [AuraAspects.Wind, AuraAspects.Force],
            ConnectedZoneIds:
            [
                Ids.Center, Ids.Wei, Ids.Li, Ids.BorderYoma, Ids.BorderSamara, Ids.BorderGreatfather,
                Ids.BorderVenture, Ids.SevenYearFestival
            ],
            LandmarkScale: 0.75f),

        new(
            ZoneId: Ids.Wei,
            DisplayName: "Wei Clan Lands",
            Kind: SacredValleyZoneKind.Clan,
            Summary: "NE valley floor between Yoma and Samara — Path of the White Fox.",
            AffiliationId: AffiliationCatalog.Ids.Wei,
            PrimaryAuraAspects: [AuraAspects.Light, AuraAspects.Dreams],
            ConnectedZoneIds:
            [
                Ids.Floor, Ids.BorderYoma, Ids.BorderSamara, Ids.FallenLeaf, Ids.HeavensGlory,
                Ids.SevenYearFestival
            ],
            LandmarkScale: 0.85f),

        new(
            ZoneId: Ids.SevenYearFestival,
            DisplayName: "Seven-Year Festival Grounds",
            Kind: SacredValleyZoneKind.Festival,
            Summary:
            "Wei-hosted circular Orus-wood arena beside the Wei lands — clan seating, school gallery, " +
            "and open grounds where all Sacred Valley clans gather to compete. " +
            "(Distinct from the half-year Spiritual Origin tests.)",
            AffiliationId: null,
            PrimaryAuraAspects: [AuraAspects.Light, AuraAspects.Dreams, AuraAspects.Force],
            ConnectedZoneIds: [Ids.Wei, Ids.Floor],
            LandmarkScale: 1.05f),

        new(
            ZoneId: Ids.Li,
            DisplayName: "Li Clan Lands",
            Kind: SacredValleyZoneKind.Clan,
            Summary: "Southern valley near The Greatfather and Dragon River — venom Path.",
            AffiliationId: AffiliationCatalog.Ids.Li,
            PrimaryAuraAspects: [AuraAspects.Venom],
            ConnectedZoneIds: [Ids.Floor, Ids.BorderGreatfather, Ids.HolyWind, Ids.BorderVenture],
            LandmarkScale: 0.85f),

        new(
            ZoneId: Ids.Kazan,
            DisplayName: "Kazan Clan Mines",
            Kind: SacredValleyZoneKind.Clan,
            Summary: "Western slopes of Mount Venture — Path of the Mountain's Heart.",
            AffiliationId: AffiliationCatalog.Ids.Kazan,
            PrimaryAuraAspects: [AuraAspects.Earth],
            ConnectedZoneIds: [Ids.BorderVenture, Ids.GoldenSword, Ids.Floor],
            LandmarkScale: 0.85f),

        new(
            ZoneId: Ids.HeavensGlory,
            DisplayName: "Heaven's Glory Peak",
            Kind: SacredValleyZoneKind.School,
            Summary: "Mount Samara — Light & Heat school of burning beams and golden glass.",
            AffiliationId: AffiliationCatalog.Ids.HeavensGlory,
            PrimaryAuraAspects: [AuraAspects.Light, AuraAspects.Heat],
            ConnectedZoneIds: [Ids.BorderSamara, Ids.Wei, Ids.FallenLeaf],
            LandmarkScale: 0.9f),

        new(
            ZoneId: Ids.GoldenSword,
            DisplayName: "Golden Sword Peak",
            Kind: SacredValleyZoneKind.School,
            Summary: "Mount Venture — Sword school named for goldsteel blades.",
            AffiliationId: AffiliationCatalog.Ids.GoldenSword,
            PrimaryAuraAspects: [AuraAspects.Sword],
            ConnectedZoneIds: [Ids.BorderVenture, Ids.Kazan],
            LandmarkScale: 0.9f),

        new(
            ZoneId: Ids.FallenLeaf,
            DisplayName: "Fallen Leaf Groves",
            Kind: SacredValleyZoneKind.School,
            Summary: "Yoma Mountain — Life school of spirit-fruits and sacred trees.",
            AffiliationId: AffiliationCatalog.Ids.FallenLeaf,
            PrimaryAuraAspects: [AuraAspects.Life],
            ConnectedZoneIds: [Ids.BorderYoma, Ids.Wei, Ids.HeavensGlory],
            LandmarkScale: 0.9f),

        new(
            ZoneId: Ids.HolyWind,
            DisplayName: "Holy Wind Heights",
            Kind: SacredValleyZoneKind.School,
            Summary: "The Greatfather — Wind, Light & Dreams school of sudden storms.",
            AffiliationId: AffiliationCatalog.Ids.HolyWind,
            PrimaryAuraAspects: [AuraAspects.Wind, AuraAspects.Light, AuraAspects.Dreams],
            ConnectedZoneIds: [Ids.BorderGreatfather, Ids.Li],
            LandmarkScale: 0.9f),

        new(
            ZoneId: Ids.BorderYoma,
            DisplayName: "Yoma Border Skirmish",
            Kind: SacredValleyZoneKind.Border,
            Summary: "Northern connector between Wei, Fallen Leaf, and the valley floor.",
            AffiliationId: null,
            PrimaryAuraAspects: [AuraAspects.Life, AuraAspects.Light, AuraAspects.Dreams],
            ConnectedZoneIds: [Ids.Wei, Ids.FallenLeaf, Ids.Floor],
            LandmarkScale: 0.65f),

        new(
            ZoneId: Ids.BorderSamara,
            DisplayName: "Samara Border Skirmish",
            Kind: SacredValleyZoneKind.Border,
            Summary: "Eastern connector under Mt Samara's halo — Wei vs Heaven's Glory approaches.",
            AffiliationId: null,
            PrimaryAuraAspects: [AuraAspects.Light, AuraAspects.Heat],
            ConnectedZoneIds: [Ids.Wei, Ids.HeavensGlory, Ids.Floor],
            LandmarkScale: 0.65f),

        new(
            ZoneId: Ids.BorderGreatfather,
            DisplayName: "Greatfather Border Skirmish",
            Kind: SacredValleyZoneKind.Border,
            Summary: "Southern connector by Dragon River — Li vs Holy Wind approaches.",
            AffiliationId: null,
            PrimaryAuraAspects: [AuraAspects.Venom, AuraAspects.Wind],
            ConnectedZoneIds: [Ids.Li, Ids.HolyWind, Ids.Floor],
            LandmarkScale: 0.65f),

        new(
            ZoneId: Ids.BorderVenture,
            DisplayName: "Venture Border Skirmish",
            Kind: SacredValleyZoneKind.Border,
            Summary: "Western mining approaches — Kazan and Golden Sword share Mount Venture.",
            AffiliationId: null,
            PrimaryAuraAspects: [AuraAspects.Earth, AuraAspects.Sword],
            ConnectedZoneIds: [Ids.Kazan, Ids.GoldenSword, Ids.Floor, Ids.Li],
            LandmarkScale: 0.65f)
    ];

    private static readonly Dictionary<string, SacredValleyZoneDefinition> ById =
        All.ToDictionary(z => z.ZoneId, StringComparer.OrdinalIgnoreCase);

    /// <summary>Zones that need starter tile/aura seeding (everything except already-seeded center landmarks).</summary>
    public static IReadOnlyList<SacredValleyZoneDefinition> SeedableZones =>
        All.Where(z => !string.Equals(z.ZoneId, Ids.Center, StringComparison.OrdinalIgnoreCase)).ToArray();

    public static SacredValleyZoneDefinition? Get(string? zoneId) =>
        !string.IsNullOrWhiteSpace(zoneId) && ById.TryGetValue(zoneId.Trim(), out var def) ? def : null;

    public static bool IsKnown(string? zoneId) => Get(zoneId) is not null;

    public static bool AreConnected(string? fromZoneId, string? toZoneId)
    {
        var from = Get(fromZoneId);
        var to = Get(toZoneId);
        if (from is null || to is null)
        {
            return false;
        }

        if (string.Equals(from.ZoneId, to.ZoneId, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return from.ConnectedZoneIds.Any(id => string.Equals(id, to.ZoneId, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Relative danger vs clan hearts (1.0 = basin baseline).
    /// Easiest in clan centers; harder toward borders, school peaks, and outer connectors.
    /// </summary>
    public static float GetDangerMultiplier(string? zoneId)
    {
        var def = Get(zoneId);
        if (def is null)
        {
            return 1f;
        }

        return def.Kind switch
        {
            SacredValleyZoneKind.Clan => 0.85f,
            SacredValleyZoneKind.Basin => 1.0f,
            SacredValleyZoneKind.Festival => 1.05f,
            SacredValleyZoneKind.Border => 1.25f,
            SacredValleyZoneKind.School => 1.4f,
            _ => 1f
        };
    }

    public static string DescribeDangerTier(string? zoneId)
    {
        var mult = GetDangerMultiplier(zoneId);
        return mult switch
        {
            <= 0.9f => "Clan heart (safer)",
            <= 1.02f => "Basin roads",
            <= 1.1f => "Gathering grounds",
            <= 1.3f => "Border skirmish",
            _ => "School peaks / wild approaches"
        };
    }

    /// <summary>
    /// Home zone for a new character: school peak if chosen, else clan lands, else central basin.
    /// </summary>
    public static string ResolveHomeZoneId(string? clanId, string? schoolId)
    {
        var school = AffiliationCatalog.Get(schoolId);
        if (school is { Kind: AffiliationKind.School })
        {
            var schoolZone = All.FirstOrDefault(z =>
                z.Kind == SacredValleyZoneKind.School &&
                string.Equals(z.AffiliationId, school.Id, StringComparison.OrdinalIgnoreCase));
            if (schoolZone is not null)
            {
                return schoolZone.ZoneId;
            }
        }

        var clan = AffiliationCatalog.Get(clanId);
        if (clan is { Kind: AffiliationKind.Clan } &&
            !string.Equals(clan.Id, AffiliationCatalog.Ids.Clanless, StringComparison.OrdinalIgnoreCase))
        {
            var clanZone = All.FirstOrDefault(z =>
                z.Kind == SacredValleyZoneKind.Clan &&
                string.Equals(z.AffiliationId, clan.Id, StringComparison.OrdinalIgnoreCase));
            if (clanZone is not null)
            {
                return clanZone.ZoneId;
            }
        }

        return Ids.Center;
    }

    /// <summary>
    /// Compact faction camp / border arena tiles (spawn at 0,0 left open).
    /// </summary>
    public static IReadOnlyList<WorldTile> BuildZoneTiles(string zoneId)
    {
        var def = Get(zoneId);
        if (def is null || string.Equals(def.ZoneId, Ids.Center, StringComparison.OrdinalIgnoreCase))
        {
            return Array.Empty<WorldTile>();
        }

        if (def.Kind == SacredValleyZoneKind.Festival)
        {
            return BuildFestivalArenaTiles(def.ZoneId);
        }

        var list = new List<WorldTile>();
        var now = DateTime.UtcNow;
        var scale = Math.Clamp(def.LandmarkScale, 0.5f, 1.2f);
        var half = (int)MathF.Round(4f * scale);
        half = Math.Clamp(half, 3, 6);

        void Add(int x, int y, float z, string type)
        {
            var maxHp = WorldTileTypes.GetDefaultMaxHealth(type);
            list.Add(new WorldTile
            {
                Id = Guid.NewGuid(),
                ZoneId = def.ZoneId,
                TileX = x,
                TileY = y,
                Z = WorldTileTypes.SnapZ(z),
                TileType = type,
                Health = maxHp,
                MaxHealth = maxHp,
                UpdatedAt = now
            });
        }

        // Simple stone ring hall east of spawn — open south face for entry.
        for (var x = 3; x <= 3 + half + 2; x++)
        {
            for (var y = -half - 1; y <= -1; y++)
            {
                var isEdge = x == 3 || x == 3 + half + 2 || y == -half - 1 || y == -1;
                var southDoor = y == -1 && x is >= 5 and <= 7;
                if (isEdge && !southDoor)
                {
                    Add(x, y, 0f, WorldTileTypes.StoneWall);
                }
                else
                {
                    Add(x, y, 0f, WorldTileTypes.StoneFloor);
                }
            }
        }

        // Courtyard stones toward spawn
        for (var x = 5; x <= 7; x++)
        {
            Add(x, 0, 0f, WorldTileTypes.StoneFloor);
        }

        // Raised plinth west of spawn for cycling / staging
        for (var x = -5; x <= -3; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                Add(x, y, 0.25f, WorldTileTypes.StoneFloor);
            }
        }

        // Border arenas get a second low wall ring for team fight staging
        if (def.Kind == SacredValleyZoneKind.Border)
        {
            for (var x = -8; x <= 8; x++)
            {
                Add(x, 8, 0f, WorldTileTypes.StoneWall);
                Add(x, -10, 0f, WorldTileTypes.StoneWall);
            }

            for (var y = -10; y <= 8; y++)
            {
                Add(-8, y, 0f, WorldTileTypes.StoneWall);
                Add(8, y, 0f, WorldTileTypes.StoneWall);
            }

            // Gate openings on each cardinal for team entries
            Add(0, 8, 0f, WorldTileTypes.StoneFloor);
            Add(0, -10, 0f, WorldTileTypes.StoneFloor);
            Add(-8, 0, 0f, WorldTileTypes.StoneFloor);
            Add(8, 0, 0f, WorldTileTypes.StoneFloor);
        }

        // Wei gets a full grounded village (tower + ring + forest) instead of the generic camp.
        if (string.Equals(def.ZoneId, Ids.Wei, StringComparison.OrdinalIgnoreCase))
        {
            return BuildWeiVillage();
        }

        // Kazan gets a compact mine village with flattened pads (not the generic Z=0 camp).
        if (string.Equals(def.ZoneId, Ids.Kazan, StringComparison.OrdinalIgnoreCase))
        {
            return BuildKazanVillage();
        }

        // Li gets a walled town with south gate + flattened pads.
        if (string.Equals(def.ZoneId, Ids.Li, StringComparison.OrdinalIgnoreCase))
        {
            return BuildLiVillage();
        }

        // Clan/school settlements also get cottage homes for night Sleep duties.
        if (def.Kind is SacredValleyZoneKind.Clan or SacredValleyZoneKind.School)
        {
            list.AddRange(SacredValleyNpcCatalog.BuildSettlementHomes(def.ZoneId));
        }

        return list;
    }

    /// <summary>
    /// Wei clan heart: climbable spiral First Elder tower, walkable village ring,
    /// corner watchtowers with doors wired to the ring, fox shrine, gardens, and forest.
    /// Structure Z = terrain + story (pavilion stair convention).
    /// </summary>
    public static IReadOnlyList<WorldTile> BuildWeiVillage()
    {
        var list = new List<WorldTile>();
        var now = DateTime.UtcNow;
        const string zoneId = Ids.Wei;
        var occupiedXy = new HashSet<(int X, int Y)>();
        var occupiedCells = new HashSet<(int X, int Y, int ZKey)>();
        // Stairwell openings: no floor on these cells at the listed relative Z.
        var openWells = new HashSet<(int X, int Y, int ZKey)>();

        void AddAbs(int x, int y, float worldZ, string type)
        {
            var snapped = WorldTileTypes.SnapZ(worldZ);
            var key = (x, y, WorldTileTypes.ToZKey(snapped));
            if (!occupiedCells.Add(key))
            {
                return;
            }

            var maxHp = WorldTileTypes.GetDefaultMaxHealth(type);
            list.Add(new WorldTile
            {
                Id = Guid.NewGuid(),
                ZoneId = zoneId,
                TileX = x,
                TileY = y,
                Z = snapped,
                TileType = type,
                Health = maxHp,
                MaxHealth = maxHp,
                UpdatedAt = now
            });
            occupiedXy.Add((x, y));
        }

        void AddStory(int x, int y, float relativeZ, string type)
        {
            var ground = TerrainHeightmap.EvaluateBaseZ(zoneId, x + 0.5f, y + 0.5f);
            AddAbs(x, y, ground + relativeZ, type);
        }

        void AddProp(int x, int y, string type)
        {
            if (occupiedXy.Contains((x, y)))
            {
                return;
            }

            var ground = TerrainHeightmap.EvaluateBaseZ(zoneId, x + 0.5f, y + 0.5f);
            var placeZ = WorldTileTypes.SnapZ(WorldTileTypes.ResolveGroundedPropZ(type, 0f, ground));
            AddAbs(x, y, placeZ, type);
        }

        bool IsWell(int x, int y, int zKey) => openWells.Contains((x, y, zKey));

        // --- Spiral First Elder tower (5×5, 8 stories, clockwise climb) ---
        // Mid-side stairs (not corners) so the south door leads straight onto the first ramp.
        // Pavilion convention: leave stair cells un-floored above; landings one step in climb direction.
        const int towerMin = -2;
        const int towerMax = 2;
        const int towerStories = 8;
        // Interior mid-sides: S, E, N, W.
        int[] spiralSx = [0, 1, 0, -1];
        int[] spiralSy = [-1, 0, 1, 0];
        string[] spiralStair =
        [
            WorldTileTypes.StairsSouth, // (0,-1) climb +Y → land (0,0) — just inside south door
            WorldTileTypes.StairsNorth, // (1,0) climb -Y → land (1,-1)
            WorldTileTypes.StairsWest,  // (0,1) climb -X → land (-1,1)
            WorldTileTypes.StairsNorth  // (-1,0) climb -Y → land (-1,-1)
        ];
        int[] landDx = [0, 0, -1, 0];
        int[] landDy = [0, -1, 0, -1];

        for (var story = 0; story < towerStories - 1; story++)
        {
            var i = story % 4;
            var sx = spiralSx[i];
            var sy = spiralSy[i];
            openWells.Add((sx, sy, WorldTileTypes.ToZKey(story)));
            openWells.Add((sx, sy, WorldTileTypes.ToZKey(story + 1))); // no floor on stair cell above
            AddStory(sx, sy, story, spiralStair[i]);
        }

        for (var story = 0; story < towerStories; story++)
        {
            var z = (float)story;
            var zKey = WorldTileTypes.ToZKey(z);
            for (var x = towerMin; x <= towerMax; x++)
            {
                for (var y = towerMin; y <= towerMax; y++)
                {
                    if (IsWell(x, y, zKey))
                    {
                        continue;
                    }

                    var edge = x is towerMin or towerMax || y is towerMin or towerMax;
                    var groundDoor = story == 0 && y == towerMin && x == 0;
                    if (edge && !groundDoor)
                    {
                        AddStory(x, y, z, story == towerStories - 1 ? WorldTileTypes.Railing : WorldTileTypes.StoneWall);
                    }
                    else if (!edge || groundDoor)
                    {
                        AddStory(x, y, z, WorldTileTypes.StoneFloor);
                    }
                }
            }
        }

        // Mark spiral landings explicitly (in case wall loop skipped an interior cell).
        for (var story = 0; story < towerStories - 1; story++)
        {
            var i = story % 4;
            var lx = spiralSx[i] + landDx[i];
            var ly = spiralSy[i] + landDy[i];
            if (lx is >= towerMin and <= towerMax && ly is >= towerMin and <= towerMax)
            {
                AddStory(lx, ly, story + 1, WorldTileTypes.StoneFloor);
            }
        }

        // --- Plaza around tower ---
        for (var x = -5; x <= 5; x++)
        {
            for (var y = -5; y <= 5; y++)
            {
                if (x is >= towerMin and <= towerMax && y is >= towerMin and <= towerMax)
                {
                    continue;
                }

                AddStory(x, y, 0f, WorldTileTypes.StoneFloor);
            }
        }

        // Plaza well / gathering plinth (west of tower door approach).
        AddStory(-4, 0, 0f, WorldTileTypes.StoneFloor);
        AddStory(-4, 1, 0.25f, WorldTileTypes.StoneFloor);
        AddStory(-4, -1, 0.25f, WorldTileTypes.StoneFloor);

        // --- Village ring path ---
        const int ring = 7;
        for (var i = -ring; i <= ring; i++)
        {
            AddStory(i, -ring, 0f, WorldTileTypes.StoneFloor);
            AddStory(i, ring, 0f, WorldTileTypes.StoneFloor);
            AddStory(-ring, i, 0f, WorldTileTypes.StoneFloor);
            AddStory(ring, i, 0f, WorldTileTypes.StoneFloor);
        }

        // Spokes plaza → ring
        for (var i = 6; i < ring; i++)
        {
            AddStory(0, i, 0f, WorldTileTypes.StoneFloor);
            AddStory(0, -i, 0f, WorldTileTypes.StoneFloor);
            AddStory(i, 0, 0f, WorldTileTypes.StoneFloor);
            AddStory(-i, 0, 0f, WorldTileTypes.StoneFloor);
        }

        void Cottage(int ox, int oy, int doorDx, int doorDy)
        {
            for (var x = ox; x <= ox + 2; x++)
            {
                for (var y = oy; y <= oy + 2; y++)
                {
                    var edge = x == ox || x == ox + 2 || y == oy || y == oy + 2;
                    var door = x == ox + doorDx && y == oy + doorDy;
                    if (edge && !door)
                    {
                        AddStory(x, y, 0f, WorldTileTypes.WoodWall);
                    }
                    else
                    {
                        AddStory(x, y, 0f, WorldTileTypes.WoodFloor);
                    }
                }
            }
        }

        // Corner watchtowers (4×4, 2 stories). One shared anchor Z so slope doesn't misalign floors/walls.
        // Mid-side double doors face the ring; stairs climb inward from the door onto a loft landing.
        void CornerWatchtower(
            int ox,
            int oy,
            int doorFace,
            int stairX,
            int stairY,
            string stairType,
            int landX,
            int landY)
        {
            const int extent = 3; // ox..ox+3
            var maxX = ox + extent;
            var maxY = oy + extent;
            // Anchor to the ring-facing door so MaxStepHeight from the ring path stays walkable.
            var doorAx = doorFace switch
            {
                0 => maxX, // east
                1 => ox,   // west
                2 => ox + 1, // south mid
                _ => ox + 1  // north mid
            };
            var doorAy = doorFace switch
            {
                0 => oy + 1,
                1 => oy + 1,
                2 => oy,
                _ => maxY
            };
            var anchor = TerrainHeightmap.EvaluateBaseZ(zoneId, doorAx + 0.5f, doorAy + 0.5f);

            void AddAnchored(int x, int y, float relativeZ, string type) =>
                AddAbs(x, y, anchor + relativeZ, type);

            bool IsDoor(int x, int y)
            {
                // Double door on the mid two cells of the ring-facing face.
                return doorFace switch
                {
                    0 => x == maxX && y >= oy + 1 && y <= oy + 2, // east
                    1 => x == ox && y >= oy + 1 && y <= oy + 2,   // west
                    2 => y == oy && x >= ox + 1 && x <= ox + 2,   // south
                    _ => y == maxY && x >= ox + 1 && x <= ox + 2  // north
                };
            }

            openWells.Add((stairX, stairY, WorldTileTypes.ToZKey(0f)));
            openWells.Add((stairX, stairY, WorldTileTypes.ToZKey(1f)));
            AddAnchored(stairX, stairY, 0f, stairType);

            for (var x = ox; x <= maxX; x++)
            {
                for (var y = oy; y <= maxY; y++)
                {
                    if (x == stairX && y == stairY)
                    {
                        continue;
                    }

                    var edge = x == ox || x == maxX || y == oy || y == maxY;
                    if (edge && !IsDoor(x, y))
                    {
                        AddAnchored(x, y, 0f, WorldTileTypes.StoneWall);
                    }
                    else
                    {
                        AddAnchored(x, y, 0f, WorldTileTypes.StoneFloor);
                    }
                }
            }

            // Loft: open well over stairs; landing floor; railing on outer edge.
            for (var x = ox; x <= maxX; x++)
            {
                for (var y = oy; y <= maxY; y++)
                {
                    if (IsWell(x, y, WorldTileTypes.ToZKey(1f)))
                    {
                        continue;
                    }

                    var edge = x == ox || x == maxX || y == oy || y == maxY;
                    var landing = x == landX && y == landY;
                    if (landing || !edge)
                    {
                        AddAnchored(x, y, 1f, WorldTileTypes.StoneFloor);
                    }
                    else
                    {
                        AddAnchored(x, y, 1f, WorldTileTypes.Railing);
                    }
                }
            }
        }

        // Cardinal cottages — doors face ring spokes.
        Cottage(-10, -1, 2, 1); // west → door (-8,0) onto ring
        Cottage(8, -1, 0, 1);   // east → door (8,0)
        Cottage(-1, -10, 1, 2); // south → door (0,-8)
        Cottage(-1, 8, 1, 0);   // north → door (0,8)

        // Corner towers — mid-side doors onto the ring (x/y=±7). Stairs climb inward from the door.
        // SW: east doors (-8,-10)/(-8,-9); stair (-9,-9) StairsWest → loft (-10,-9)
        CornerWatchtower(-11, -11, doorFace: 0, stairX: -9, stairY: -9,
            stairType: WorldTileTypes.StairsWest, landX: -10, landY: -9);
        // SE: west doors (8,-10)/(8,-9); stair (9,-9) StairsEast → loft (10,-9)
        CornerWatchtower(8, -11, doorFace: 1, stairX: 9, stairY: -9,
            stairType: WorldTileTypes.StairsEast, landX: 10, landY: -9);
        // NW: south doors (-10,8)/(-9,8); stair (-9,9) StairsSouth → loft (-9,10)
        CornerWatchtower(-11, 8, doorFace: 2, stairX: -9, stairY: 9,
            stairType: WorldTileTypes.StairsSouth, landX: -9, landY: 10);
        // NE: west doors (8,9)/(8,10); stair (9,9) StairsEast → loft (10,9)
        CornerWatchtower(8, 8, doorFace: 1, stairX: 9, stairY: 9,
            stairType: WorldTileTypes.StairsEast, landX: 10, landY: 9);

        // Crafter hall + dye yard (east).
        for (var x = 5; x <= 10; x++)
        {
            for (var y = -4; y <= -1; y++)
            {
                var edge = x is 5 or 10 || y is -4 or -1;
                var door = y == -1 && x is >= 6 and <= 8;
                if (edge && !door)
                {
                    AddStory(x, y, 0f, WorldTileTypes.StoneWall);
                }
                else
                {
                    AddStory(x, y, 0f, WorldTileTypes.StoneFloor);
                }
            }
        }

        // Dye-yard props / benches outside hall.
        AddStory(6, 1, 0f, WorldTileTypes.WoodFloor);
        AddStory(7, 1, 0f, WorldTileTypes.WoodFloor);
        AddStory(8, 1, 0f, WorldTileTypes.WoodFloor);
        AddStory(6, 2, 0f, WorldTileTypes.Railing);
        AddStory(8, 2, 0f, WorldTileTypes.Railing);

        // Fox shrine south of plaza (door north onto spoke).
        for (var x = -2; x <= 2; x++)
        {
            for (var y = -9; y <= -6; y++)
            {
                var edge = x is -2 or 2 || y is -9 or -6;
                var door = y == -6 && x is >= -1 and <= 1;
                if (edge && !door)
                {
                    AddStory(x, y, 0f, WorldTileTypes.WoodWall);
                }
                else
                {
                    AddStory(x, y, 0f, WorldTileTypes.WoodFloor);
                }
            }
        }

        // Shrine garden ring.
        foreach (var (x, y) in new (int, int)[]
                 {
                     (-3, -7), (3, -7), (-3, -8), (3, -8), (-2, -10), (0, -10), (2, -10)
                 })
        {
            AddProp(x, y, WorldTileTypes.Flower);
        }

        // Training posts west of plaza.
        AddStory(-6, -2, 0f, WorldTileTypes.WoodFloor);
        AddStory(-6, -1, 0f, WorldTileTypes.WoodFloor);
        AddStory(-6, 0, 0f, WorldTileTypes.WoodFloor);
        AddStory(-6, 1, 0f, WorldTileTypes.WoodFloor);
        AddStory(-7, -1, 0f, WorldTileTypes.Railing);
        AddStory(-7, 1, 0f, WorldTileTypes.Railing);

        // North gate + short approach road into forest.
        AddStory(-1, 9, 0f, WorldTileTypes.StoneWall);
        AddStory(1, 9, 0f, WorldTileTypes.StoneWall);
        AddStory(0, 9, 0f, WorldTileTypes.StoneFloor);
        for (var y = 10; y <= 14; y++)
        {
            AddStory(0, y, 0f, WorldTileTypes.StoneFloor);
        }

        // Herb garden beds near west cottages.
        foreach (var (x, y) in new (int, int)[]
                 {
                     (-9, 2), (-9, 3), (-8, 3), (-11, 0), (-11, 1), (9, 2), (10, 2), (10, 0)
                 })
        {
            AddProp(x, y, y % 2 == 0 ? WorldTileTypes.Herb : WorldTileTypes.Flower);
        }

        // Orchard pockets just outside the ring (before deep forest).
        foreach (var (x, y) in new (int, int)[]
                 {
                     (-12, -3), (-13, 2), (-12, 5), (12, -4), (13, 1), (12, 6),
                     (-5, -12), (3, -13), (-4, 12), (5, 13), (0, -14), (0, 15)
                 })
        {
            AddProp(x, y, WorldTileTypes.AuraTree);
        }

        // --- Surrounding forest ---
        for (var x = -24; x <= 24; x++)
        {
            for (var y = -24; y <= 24; y++)
            {
                var ax = Math.Abs(x);
                var ay = Math.Abs(y);
                var manh = ax + ay;
                var cheb = Math.Max(ax, ay);
                if (cheb <= ring + 3 || manh < 13)
                {
                    continue;
                }

                if (occupiedXy.Contains((x, y)))
                {
                    continue;
                }

                var h = unchecked(x * 73856093 ^ y * 19349663 ^ 0x5E1);
                var roll = Math.Abs(h) % 100;
                if (cheb <= 18)
                {
                    if (roll < 42)
                    {
                        AddProp(x, y, roll % 9 == 0 ? WorldTileTypes.AuraTree : WorldTileTypes.Tree);
                    }
                    else if (roll < 52)
                    {
                        AddProp(x, y, WorldTileTypes.Bush);
                    }
                    else if (roll < 58)
                    {
                        AddProp(x, y, WorldTileTypes.Flower);
                    }
                    else if (roll < 62)
                    {
                        AddProp(x, y, WorldTileTypes.Sapling);
                    }
                    else if (roll < 66)
                    {
                        AddProp(x, y, WorldTileTypes.Rock);
                    }
                }
                else if (roll < 26)
                {
                    AddProp(x, y, WorldTileTypes.Tree);
                }
                else if (roll < 32)
                {
                    AddProp(x, y, WorldTileTypes.Bush);
                }
            }
        }

        return list;
    }

    /// <summary>Legacy name — prefer <see cref="BuildWeiVillage"/>.</summary>
    public static IReadOnlyList<WorldTile> BuildWeiHeartLandmarks() => BuildWeiVillage();

    /// <summary>
    /// Kazan clan heart: earth-loving mine town carved into Mount Venture —
    /// stone plaza, main adit, dugout/cave dwellings, forge + Heartstone chambers in the mountain.
    /// Door-anchored stone rooms + <see cref="BuildKazanVillagePads"/> keep interiors walkable.
    /// Compact vs Wei forest ring (net density).
    /// </summary>
    public static IReadOnlyList<WorldTile> BuildKazanVillage()
    {
        var list = new List<WorldTile>();
        var now = DateTime.UtcNow;
        const string zoneId = Ids.Kazan;
        var occupiedXy = new HashSet<(int X, int Y)>();
        var occupiedCells = new HashSet<(int X, int Y, int ZKey)>();

        void AddAbs(int x, int y, float worldZ, string type)
        {
            var snapped = WorldTileTypes.SnapZ(worldZ);
            var key = (x, y, WorldTileTypes.ToZKey(snapped));
            if (!occupiedCells.Add(key))
            {
                return;
            }

            var maxHp = WorldTileTypes.GetDefaultMaxHealth(type);
            list.Add(new WorldTile
            {
                Id = Guid.NewGuid(),
                ZoneId = zoneId,
                TileX = x,
                TileY = y,
                Z = snapped,
                TileType = type,
                Health = maxHp,
                MaxHealth = maxHp,
                UpdatedAt = now
            });
            occupiedXy.Add((x, y));
        }

        void AddProp(int x, int y, string type)
        {
            if (occupiedXy.Contains((x, y)))
            {
                return;
            }

            var ground = TerrainHeightmap.EvaluateBaseZ(zoneId, x + 0.5f, y + 0.5f);
            var placeZ = WorldTileTypes.SnapZ(WorldTileTypes.ResolveGroundedPropZ(type, 0f, ground));
            AddAbs(x, y, placeZ, type);
        }

        // Stone dugout / cave chamber: single pad Z, door opening, cliff face above non-door edges.
        void Dugout(int ox, int oy, int doorDx, int doorDy, float padZ)
        {
            var doorX = ox + doorDx;
            var doorY = oy + doorDy;
            for (var x = ox; x <= ox + 2; x++)
            {
                for (var y = oy; y <= oy + 2; y++)
                {
                    var edge = x == ox || x == ox + 2 || y == oy || y == oy + 2;
                    var door = x == doorX && y == doorY;
                    if (edge && !door)
                    {
                        AddAbs(x, y, padZ, WorldTileTypes.StoneWall);
                        // Cliff mass above the dugout rim (reads as mountain face, not freestanding cottage).
                        AddAbs(x, y, padZ + 1f, WorldTileTypes.StoneWall);
                    }
                    else
                    {
                        AddAbs(x, y, padZ, WorldTileTypes.StoneFloor);
                    }
                }
            }
        }

        void StoneChamber(
            int minX,
            int maxX,
            int minY,
            int maxY,
            float padZ,
            Func<int, int, bool> isDoor,
            bool cliffRoof = true)
        {
            for (var x = minX; x <= maxX; x++)
            {
                for (var y = minY; y <= maxY; y++)
                {
                    var edge = x == minX || x == maxX || y == minY || y == maxY;
                    var door = isDoor(x, y);
                    if (edge && !door)
                    {
                        AddAbs(x, y, padZ, WorldTileTypes.StoneWall);
                        if (cliffRoof)
                        {
                            AddAbs(x, y, padZ + 1f, WorldTileTypes.StoneWall);
                        }
                    }
                    else
                    {
                        AddAbs(x, y, padZ, WorldTileTypes.StoneFloor);
                    }
                }
            }
        }

        const float floorZ = 0f;

        // --- Working plaza cut against the mountain (east of the adit) ---
        for (var x = -3; x <= 3; x++)
        {
            for (var y = -3; y <= 3; y++)
            {
                AddAbs(x, y, floorZ, WorldTileTypes.StoneFloor);
            }
        }

        // --- Main adit into Mount Venture (west) ---
        // Mouth at plaza edge; gallery runs west into dugout homes / forge / Heartstone.
        for (var x = -4; x >= -10; x--)
        {
            AddAbs(x, 0, floorZ, WorldTileTypes.StoneFloor);
            if (x <= -5)
            {
                // Leave (-8,±1) open for Brann / Orepit chamber doors off the gallery.
                var sideDoor = x == -8;
                if (!sideDoor)
                {
                    AddAbs(x, -1, floorZ, WorldTileTypes.StoneWall);
                    AddAbs(x, 1, floorZ, WorldTileTypes.StoneWall);
                    AddAbs(x, -1, floorZ + 1f, WorldTileTypes.StoneWall);
                    AddAbs(x, 1, floorZ + 1f, WorldTileTypes.StoneWall);
                }
            }
        }

        // Adit mouth frame (carved cliff).
        AddAbs(-4, -1, floorZ, WorldTileTypes.StoneWall);
        AddAbs(-4, 1, floorZ, WorldTileTypes.StoneWall);
        AddAbs(-4, -1, floorZ + 1f, WorldTileTypes.StoneWall);
        AddAbs(-4, 1, floorZ + 1f, WorldTileTypes.StoneWall);
        AddAbs(-4, 0, floorZ + 1f, WorldTileTypes.Railing); // lintel feel over mouth

        // --- Carve dugouts / chambers FIRST, then pack leftover mountain mass around them ---
        // Mira family dugout — door south onto plaza; hospitality chest stays at (-2,4).
        Dugout(-3, 3, doorDx: 1, doorDy: 2, padZ: floorZ);
        AddAbs(-2, 5, floorZ, WorldTileTypes.StoneFloor); // doorstep onto plaza path
        AddAbs(0, 4, floorZ, WorldTileTypes.StoneFloor);
        AddAbs(-1, 4, floorZ, WorldTileTypes.StoneFloor);

        // Aunt Stonekettle — NW cliff dugout, door east toward Mira/plaza
        Dugout(-8, 4, doorDx: 2, doorDy: 1, padZ: floorZ);
        AddAbs(-5, 5, floorZ, WorldTileTypes.StoneFloor);

        // Gate Watch dugout — north cliff, door south to Venture road
        Dugout(-1, 7, doorDx: 1, doorDy: 0, padZ: floorZ);
        AddAbs(0, 7, floorZ, WorldTileTypes.StoneFloor);
        AddAbs(0, 8, floorZ, WorldTileTypes.StoneFloor);
        AddAbs(0, 9, floorZ, WorldTileTypes.StoneFloor);
        AddAbs(-1, 9, floorZ, WorldTileTypes.StoneWall);
        AddAbs(1, 9, floorZ, WorldTileTypes.StoneWall);
        AddAbs(-1, 9, floorZ + 1f, WorldTileTypes.StoneWall);
        AddAbs(1, 9, floorZ + 1f, WorldTileTypes.StoneWall);

        // Cousin Tam — shallow NE bank dugout (still stone, door south)
        Dugout(1, 5, doorDx: 1, doorDy: 0, padZ: floorZ);
        AddAbs(2, 5, floorZ, WorldTileTypes.StoneFloor);

        // Apprentice Pell — east bank bunk dugout, door west to ore yard
        Dugout(4, 2, doorDx: 0, doorDy: 1, padZ: floorZ);
        AddAbs(4, 3, floorZ, WorldTileTypes.StoneFloor);

        // Brann sleep chamber — off north wall of main gallery
        StoneChamber(
            -9, -7, 1, 3, floorZ,
            (x, y) => x == -8 && y == 1,
            cliffRoof: true);
        AddAbs(-8, 1, floorZ, WorldTileTypes.StoneFloor); // door into gallery

        // Orepit sleep — off south wall of gallery; south opening into forge spur
        StoneChamber(
            -9, -7, -3, -1, floorZ,
            (x, y) => (x == -8 && y == -1) || (x == -8 && y == -3),
            cliffRoof: true);

        // Forge workshop chamber (Orepit teach) — deeper south spur
        StoneChamber(
            -11, -8, -5, -3, floorZ,
            (x, y) => x == -8 && y == -3,
            cliffRoof: true);

        // Heartstone hall (Brann teach) — deep west chamber at gallery end
        StoneChamber(
            -12, -9, -2, 2, floorZ,
            (x, y) => x == -9 && y == 0,
            cliffRoof: true);

        // Pack solid mountain around carved voids (skips occupied dugout/gallery cells).
        for (var x = -13; x <= -4; x++)
        {
            for (var y = -6; y <= 8; y++)
            {
                if (occupiedXy.Contains((x, y)))
                {
                    continue;
                }

                AddAbs(x, y, floorZ, WorldTileTypes.StoneWall);
                AddAbs(x, y, floorZ + 1f, WorldTileTypes.StoneWall);
            }
        }

        // Ore-sort yard east of plaza (open stone pads, not wood cottages)
        for (var x = 4; x <= 6; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                AddAbs(x, y, floorZ, WorldTileTypes.StoneFloor);
            }
        }

        // Training niches cut into south bank of plaza
        AddAbs(-2, -4, floorZ, WorldTileTypes.StoneFloor);
        AddAbs(-1, -4, floorZ, WorldTileTypes.StoneFloor);
        AddAbs(0, -4, floorZ, WorldTileTypes.StoneFloor);
        AddAbs(-2, -5, floorZ, WorldTileTypes.StoneWall);
        AddAbs(0, -5, floorZ, WorldTileTypes.StoneWall);
        AddAbs(-1, -5, floorZ, WorldTileTypes.Railing);

        // Sparse outer scree / moss (mountain aesthetic, low density)
        foreach (var (x, y) in new (int, int)[]
                 {
                     (8, 0), (8, 3), (7, -3), (5, 6), (3, 9), (-3, 10), (2, -7), (6, -5), (-13, 1)
                 })
        {
            AddProp(x, y, WorldTileTypes.Rock);
        }

        foreach (var (x, y) in new (int, int)[]
                 {
                     (7, 5), (-2, 11), (4, -7), (-13, 4)
                 })
        {
            AddProp(x, y, WorldTileTypes.Boulder);
        }

        foreach (var (x, y) in new (int, int)[]
                 {
                     (3, 4), (5, -3), (-3, 6), (1, -5)
                 })
        {
            AddProp(x, y, WorldTileTypes.EarthMoss);
        }

        return list;
    }

    /// <summary>
    /// Terrain pads: flat dugout/gallery floors at Z 0, raised mountain mass around the west cliff
    /// so Venture reads as a slope the Kazan cut homes into.
    /// </summary>
    public static IReadOnlyList<TerrainVertex> BuildKazanVillagePads()
    {
        var now = DateTime.UtcNow;
        const string zoneId = Ids.Kazan;
        var byKey = new Dictionary<(int X, int Y), TerrainVertex>();

        void SetVertex(int vx, int vy, float z)
        {
            var snapped = WorldTileTypes.SnapZ(Math.Clamp(z, TerrainHeightmap.MinSculptedZ, TerrainHeightmap.MaxSculptedZ));
            byKey[(vx, vy)] = new TerrainVertex
            {
                Id = Guid.NewGuid(),
                ZoneId = zoneId,
                VertexX = vx,
                VertexY = vy,
                Z = snapped,
                UpdatedAt = now
            };
        }

        void FlattenRect(int minTileX, int maxTileX, int minTileY, int maxTileY, float padZ)
        {
            for (var vx = minTileX; vx <= maxTileX + 1; vx++)
            {
                for (var vy = minTileY; vy <= maxTileY + 1; vy++)
                {
                    SetVertex(vx, vy, padZ);
                }
            }
        }

        // Walkable mine + plaza + dugouts stay level.
        FlattenRect(-3, 3, -3, 3, 0f);             // plaza
        FlattenRect(-12, -4, -1, 1, 0f);           // main adit gallery
        FlattenRect(-3, -1, 3, 5, 0f);             // Mira dugout
        FlattenRect(-8, -6, 4, 6, 0f);             // Ressa dugout
        FlattenRect(-1, 1, 7, 9, 0f);              // gate watch + Venture road
        FlattenRect(1, 3, 5, 7, 0f);               // Tam dugout
        FlattenRect(4, 6, 2, 4, 0f);               // Pell dugout
        FlattenRect(-9, -7, 1, 3, 0f);             // Brann sleep
        FlattenRect(-9, -7, -3, -1, 0f);           // Orepit sleep
        FlattenRect(-11, -8, -5, -3, 0f);          // forge
        FlattenRect(-12, -9, -2, 2, 0f);           // Heartstone
        FlattenRect(4, 6, -1, 1, 0f);              // ore yard
        FlattenRect(-2, 0, -5, -4, 0f);            // training niches

        // Raised mountain mass west / north of the cut (cliff silhouette around dugouts).
        const float mountainZ = 1.25f;
        for (var vx = -14; vx <= -3; vx++)
        {
            for (var vy = -7; vy <= 11; vy++)
            {
                // Do not raise vertices that define walkable floor quads already flattened to 0.
                if (byKey.TryGetValue((vx, vy), out var existing) && existing.Z <= 0.01f)
                {
                    continue;
                }

                SetVertex(vx, vy, mountainZ);
            }
        }

        // Re-assert floor flats so mountain raise does not overwrite gallery / dugout pads.
        FlattenRect(-3, 3, -3, 3, 0f);
        FlattenRect(-12, -4, -1, 1, 0f);
        FlattenRect(-3, -1, 3, 5, 0f);
        FlattenRect(-8, -6, 4, 6, 0f);
        FlattenRect(-1, 1, 7, 9, 0f);
        FlattenRect(1, 3, 5, 7, 0f);
        FlattenRect(4, 6, 2, 4, 0f);
        FlattenRect(-9, -7, 1, 3, 0f);
        FlattenRect(-9, -7, -3, -1, 0f);
        FlattenRect(-11, -8, -5, -3, 0f);
        FlattenRect(-12, -9, -2, 2, 0f);
        FlattenRect(4, 6, -1, 1, 0f);
        FlattenRect(-2, 0, -5, -4, 0f);

        return byKey.Values.ToArray();
    }

    /// <summary>
    /// Door-anchor pad height for Kazan dugouts / galleries (mine floors are cut flat at Z 0).
    /// </summary>
    public static float ResolveKazanPadZ(int doorTileX, int doorTileY)
    {
        // Walkable mine architecture is intentionally leveled; natural heightmap is only for outer scree.
        _ = doorTileX;
        _ = doorTileY;
        return 0f;
    }

    /// <summary>
    /// Li clan heart: walled serpent-tree town with a clear south gate, family cottages,
    /// venomkettle hall, and Markuth teach hall. Buildings use a single door-anchor Z
    /// (Wei watchtower pattern) and expect <see cref="BuildLiVillagePads"/> terrain flats.
    /// Compact vs Wei forest ring; denser than the old generic camp.
    /// </summary>
    public static IReadOnlyList<WorldTile> BuildLiVillage()
    {
        var list = new List<WorldTile>();
        var now = DateTime.UtcNow;
        const string zoneId = Ids.Li;
        var occupiedXy = new HashSet<(int X, int Y)>();
        var occupiedCells = new HashSet<(int X, int Y, int ZKey)>();

        void AddAbs(int x, int y, float worldZ, string type)
        {
            var snapped = WorldTileTypes.SnapZ(worldZ);
            var key = (x, y, WorldTileTypes.ToZKey(snapped));
            if (!occupiedCells.Add(key))
            {
                return;
            }

            var maxHp = WorldTileTypes.GetDefaultMaxHealth(type);
            list.Add(new WorldTile
            {
                Id = Guid.NewGuid(),
                ZoneId = zoneId,
                TileX = x,
                TileY = y,
                Z = snapped,
                TileType = type,
                Health = maxHp,
                MaxHealth = maxHp,
                UpdatedAt = now
            });
            occupiedXy.Add((x, y));
        }

        void AddProp(int x, int y, string type)
        {
            if (occupiedXy.Contains((x, y)))
            {
                return;
            }

            var ground = TerrainHeightmap.EvaluateBaseZ(zoneId, x + 0.5f, y + 0.5f);
            var placeZ = WorldTileTypes.SnapZ(WorldTileTypes.ResolveGroundedPropZ(type, 0f, ground));
            AddAbs(x, y, placeZ, type);
        }

        // Door-anchored building: entire footprint shares one Z so interiors stay flush on slopes.
        void AnchoredCottage(int ox, int oy, int doorDx, int doorDy, bool stone = false)
        {
            var doorX = ox + doorDx;
            var doorY = oy + doorDy;
            var padZ = ResolveLiPadZ(doorX, doorY);
            var wall = stone ? WorldTileTypes.StoneWall : WorldTileTypes.WoodWall;
            var floor = stone ? WorldTileTypes.StoneFloor : WorldTileTypes.WoodFloor;

            for (var x = ox; x <= ox + 2; x++)
            {
                for (var y = oy; y <= oy + 2; y++)
                {
                    var edge = x == ox || x == ox + 2 || y == oy || y == oy + 2;
                    var door = x == doorX && y == doorY;
                    if (edge && !door)
                    {
                        AddAbs(x, y, padZ, wall);
                    }
                    else
                    {
                        AddAbs(x, y, padZ, floor);
                    }
                }
            }
        }

        void AnchoredHall(int minX, int maxX, int minY, int maxY, int doorMinX, int doorMaxX, int doorY)
        {
            var doorMidX = (doorMinX + doorMaxX) / 2;
            var padZ = ResolveLiPadZ(doorMidX, doorY);
            for (var x = minX; x <= maxX; x++)
            {
                for (var y = minY; y <= maxY; y++)
                {
                    var edge = x == minX || x == maxX || y == minY || y == maxY;
                    var door = y == doorY && x >= doorMinX && x <= doorMaxX;
                    if (edge && !door)
                    {
                        AddAbs(x, y, padZ, WorldTileTypes.StoneWall);
                    }
                    else
                    {
                        AddAbs(x, y, padZ, WorldTileTypes.StoneFloor);
                    }
                }
            }
        }

        // --- Central plaza (natural clearing ~Z 0) ---
        for (var x = -3; x <= 3; x++)
        {
            for (var y = -3; y <= 3; y++)
            {
                AddAbs(x, y, 0f, WorldTileTypes.StoneFloor);
            }
        }

        // Path spokes toward cottages / halls / south gate
        for (var y = 4; y <= 5; y++)
        {
            AddAbs(0, y, 0f, WorldTileTypes.StoneFloor);
            AddAbs(-2, y, ResolveLiPadZ(-2, y), WorldTileTypes.StoneFloor);
        }

        for (var x = 4; x <= 5; x++)
        {
            AddAbs(x, -1, ResolveLiPadZ(x, -1), WorldTileTypes.StoneFloor);
        }

        for (var y = -4; y >= -8; y--)
        {
            AddAbs(0, y, ResolveLiPadZ(0, y), WorldTileTypes.StoneFloor);
        }

        for (var x = -4; x >= -5; x--)
        {
            AddAbs(x, 0, ResolveLiPadZ(x, 0), WorldTileTypes.StoneFloor);
        }

        // Saet family cottage — door south onto path; hospitality chest stays at (-2,4).
        AnchoredCottage(-3, 3, doorDx: 1, doorDy: 2);
        // Herb-picker cousin NE
        AnchoredCottage(1, 5, doorDx: 1, doorDy: 0);
        // Aunt Vinekettle NW
        AnchoredCottage(-7, 4, doorDx: 2, doorDy: 1);
        // Markuth sleep cottage west
        AnchoredCottage(-8, 1, doorDx: 2, doorDy: 1);
        // Venomkettle sleep cottage SW
        AnchoredCottage(-8, -2, doorDx: 2, doorDy: 1);
        // Apprentice bunk east of plaza
        AnchoredCottage(5, 2, doorDx: 0, doorDy: 1);

        // Venomkettle craft hall (east) — door west onto path
        AnchoredHall(5, 9, -3, 0, doorMinX: 5, doorMaxX: 5, doorY: -1);
        // Markuth teach hall (SE) — door north
        AnchoredHall(3, 8, -8, -4, doorMinX: 4, doorMaxX: 6, doorY: -4);

        // Training posts west of plaza
        var trainZ = ResolveLiPadZ(-5, -1);
        AddAbs(-5, -2, trainZ, WorldTileTypes.WoodFloor);
        AddAbs(-5, -1, trainZ, WorldTileTypes.WoodFloor);
        AddAbs(-5, 0, trainZ, WorldTileTypes.WoodFloor);
        AddAbs(-6, -1, trainZ, WorldTileTypes.Railing);
        AddAbs(-6, 0, trainZ, WorldTileTypes.Railing);

        // --- Town wall with clear south gate (Dragon River approach) ---
        // One ring Z for every perimeter wall/pad vertex. Per-cell ResolveLiPadZ + side-strip
        // pads previously disagreed on shared verts → walls below terrain (invisible collision).
        const int wallMin = -10;
        const int wallMax = 10;
        var wallRingZ = ResolveLiPadZ(0, wallMin);

        for (var x = wallMin; x <= wallMax; x++)
        {
            for (var y = wallMin; y <= wallMax; y++)
            {
                var onPerimeter = x == wallMin || x == wallMax || y == wallMin || y == wallMax;
                if (!onPerimeter)
                {
                    continue;
                }

                // South gate opening: three-wide floor entry at y = wallMin.
                var southGate = y == wallMin && x is >= -1 and <= 1;
                if (southGate)
                {
                    AddAbs(x, y, wallRingZ, WorldTileTypes.StoneFloor);
                }
                else
                {
                    AddAbs(x, y, wallRingZ, WorldTileTypes.StoneWall);
                }
            }
        }

        // Gate towers flanking the south opening (one tile thicker, still grounded).
        AddAbs(-2, -10, wallRingZ, WorldTileTypes.StoneWall);
        AddAbs(-2, -9, wallRingZ, WorldTileTypes.StoneWall);
        AddAbs(2, -10, wallRingZ, WorldTileTypes.StoneWall);
        AddAbs(2, -9, wallRingZ, WorldTileTypes.StoneWall);

        // Gatehouse tunnel just inside the gate: three-wide N–S floors so the loft no longer
        // walls off the throat (V1 cottage south face blocked x=-1..1 at y=-9).
        for (var y = -9; y <= -7; y++)
        {
            for (var x = -1; x <= 1; x++)
            {
                // Keep flanks as walls north of the throat; y=-9 stays fully open with the gate.
                var sideWall = (x is -1 or 1) && y != -9;
                AddAbs(x, y, wallRingZ, sideWall ? WorldTileTypes.StoneWall : WorldTileTypes.StoneFloor);
            }
        }

        // Approach road south of the gate (outside the wall).
        for (var y = -14; y <= -11; y++)
        {
            AddAbs(0, y, ResolveLiPadZ(0, y), WorldTileTypes.StoneFloor);
            AddAbs(-1, y, ResolveLiPadZ(-1, y), WorldTileTypes.StoneFloor);
            AddAbs(1, y, ResolveLiPadZ(1, y), WorldTileTypes.StoneFloor);
        }

        // Herb / vine props inside + sparse riverbank flora outside (avoid Wei-scale forest).
        foreach (var (x, y) in new (int, int)[]
                 {
                     (-5, 6), (6, 5), (-8, 6), (3, -2), (-4, 7), (4, 4), (-3, -5), (7, -6)
                 })
        {
            AddProp(x, y, WorldTileTypes.Herb);
        }

        foreach (var (x, y) in new (int, int)[]
                 {
                     (-9, 5), (8, 1), (-4, -5), (2, 7), (-6, -5), (9, -3)
                 })
        {
            AddProp(x, y, WorldTileTypes.Bush);
        }

        foreach (var (x, y) in new (int, int)[]
                 {
                     (-12, 0), (-12, 3), (12, -2), (11, 4), (-3, -16), (3, -15), (0, -17), (-8, 12), (8, 11)
                 })
        {
            AddProp(x, y, WorldTileTypes.Tree);
        }

        foreach (var (x, y) in new (int, int)[]
                 {
                     (-11, -4), (11, -5), (-7, 11), (6, 12), (4, -13)
                 })
        {
            AddProp(x, y, WorldTileTypes.AuraTree);
        }

        return list;
    }

    /// <summary>
    /// Flattened terrain vertex pads under Li buildings / wall / gate so door steps stay within MaxStepHeight.
    /// </summary>
    public static IReadOnlyList<TerrainVertex> BuildLiVillagePads()
    {
        var now = DateTime.UtcNow;
        const string zoneId = Ids.Li;
        var byKey = new Dictionary<(int X, int Y), TerrainVertex>();

        void FlattenRect(int minTileX, int maxTileX, int minTileY, int maxTileY, float padZ)
        {
            var z = WorldTileTypes.SnapZ(Math.Clamp(padZ, TerrainHeightmap.MinSculptedZ, TerrainHeightmap.MaxSculptedZ));
            // Tile (x,y) uses vertices (x,y), (x+1,y), (x,y+1), (x+1,y+1).
            for (var vx = minTileX; vx <= maxTileX + 1; vx++)
            {
                for (var vy = minTileY; vy <= maxTileY + 1; vy++)
                {
                    byKey[(vx, vy)] = new TerrainVertex
                    {
                        Id = Guid.NewGuid(),
                        ZoneId = zoneId,
                        VertexX = vx,
                        VertexY = vy,
                        Z = z,
                        UpdatedAt = now
                    };
                }
            }
        }

        // Plaza stays at natural 0; pin vertices so hills don't creep in.
        FlattenRect(-3, 3, -3, 3, 0f);

        // Cottages / halls / yards — pad Z matches door-anchor used by BuildLiVillage.
        FlattenRect(-3, -1, 3, 5, ResolveLiPadZ(-2, 5));       // Saet
        FlattenRect(1, 3, 5, 7, ResolveLiPadZ(2, 5));          // cousin
        FlattenRect(-7, -5, 4, 6, ResolveLiPadZ(-5, 5));       // aunt
        FlattenRect(-8, -6, 1, 3, ResolveLiPadZ(-6, 2));       // Markuth home
        FlattenRect(-8, -6, -2, 0, ResolveLiPadZ(-6, -1));     // Venomkettle home
        FlattenRect(5, 7, 2, 4, ResolveLiPadZ(5, 3));          // apprentice
        FlattenRect(5, 9, -3, 0, ResolveLiPadZ(5, -1));        // craft hall
        FlattenRect(3, 8, -8, -4, ResolveLiPadZ(5, -4));       // Markuth hall
        FlattenRect(-6, -5, -2, 0, ResolveLiPadZ(-5, -1));     // training posts

        // Path spokes + south gate corridor + approach road.
        FlattenRect(-2, 0, 4, 5, ResolveLiPadZ(-2, 5));
        FlattenRect(4, 5, -1, -1, ResolveLiPadZ(5, -1));
        FlattenRect(-1, 1, -8, -4, ResolveLiPadZ(0, -6));
        FlattenRect(-5, -4, 0, 0, ResolveLiPadZ(-5, 0));

        // Perimeter wall pads: one ring Z (must match BuildLiVillage wallRingZ) so shared
        // strip vertices never bury wall tiles under terrain.
        var wallRingZ = ResolveLiPadZ(0, -10);
        FlattenRect(-10, 10, -10, -10, wallRingZ); // south wall line + gate
        FlattenRect(-10, -10, -10, 10, wallRingZ); // west wall
        FlattenRect(10, 10, -10, 10, wallRingZ);   // east wall
        FlattenRect(-10, 10, 10, 10, wallRingZ);   // north wall
        FlattenRect(-2, 2, -9, -7, wallRingZ);     // gate towers + gatehouse tunnel
        FlattenRect(-1, 1, -14, -11, ResolveLiPadZ(0, -12));   // approach road

        return byKey.Values.ToArray();
    }

    /// <summary>
    /// Door-anchor pad height for Li: snap natural heightmap at the door cell so outdoor approach matches floors.
    /// </summary>
    public static float ResolveLiPadZ(int doorTileX, int doorTileY)
    {
        var raw = TerrainHeightmap.EvaluateBaseZ(Ids.Li, doorTileX + 0.5f, doorTileY + 0.5f);
        return WorldTileTypes.SnapZ(Math.Clamp(raw, TerrainHeightmap.MinSculptedZ, TerrainHeightmap.MaxSculptedZ));
    }

    /// <summary>
    /// Wei-hosted Seven-Year Festival: circular white Orus-wood arena, clan seating banks,
    /// and a raised school viewing box. Spawn stays open at the arena center.
    /// </summary>
    public static IReadOnlyList<WorldTile> BuildFestivalArenaTiles(string zoneId)
    {
        var list = new List<WorldTile>();
        var now = DateTime.UtcNow;
        const int arenaRadius = 5;
        const int wallRadius = 6;

        void Add(int x, int y, float z, string type)
        {
            var maxHp = WorldTileTypes.GetDefaultMaxHealth(type);
            list.Add(new WorldTile
            {
                Id = Guid.NewGuid(),
                ZoneId = zoneId,
                TileX = x,
                TileY = y,
                Z = WorldTileTypes.SnapZ(z),
                TileType = type,
                Health = maxHp,
                MaxHealth = maxHp,
                UpdatedAt = now
            });
        }

        bool IsCardinalGate(int x, int y) =>
            (x == 0 && (y == wallRadius || y == -wallRadius)) ||
            (y == 0 && (x == wallRadius || x == -wallRadius));

        // Circular Orus-wood arena floor + outer wall ring with clan procession gates.
        for (var x = -wallRadius; x <= wallRadius; x++)
        {
            for (var y = -wallRadius; y <= wallRadius; y++)
            {
                var r2 = x * x + y * y;
                if (r2 > wallRadius * wallRadius + wallRadius)
                {
                    continue;
                }

                if (r2 >= (wallRadius - 1) * (wallRadius - 1))
                {
                    if (IsCardinalGate(x, y))
                    {
                        Add(x, y, 0f, WorldTileTypes.WoodFloor);
                    }
                    else
                    {
                        Add(x, y, 0f, WorldTileTypes.WoodWall);
                    }
                }
                else if (r2 <= arenaRadius * arenaRadius)
                {
                    Add(x, y, 0f, WorldTileTypes.WoodFloor);
                }
            }
        }

        // Clan seating banks (tiered Orus wood) — Wei NE, Li SE, Kazan SW.
        void ClanBank(int ox, int oy)
        {
            for (var x = ox; x <= ox + 3; x++)
            {
                for (var y = oy; y <= oy + 2; y++)
                {
                    var front = y == oy;
                    Add(x, y, front ? 0.25f : 0.5f, WorldTileTypes.WoodFloor);
                }

                Add(x, oy + 3, 0.75f, WorldTileTypes.Railing);
            }
        }

        ClanBank(7, 3);    // Wei (purple/white) — NE of arena
        ClanBank(7, -6);   // Li (green/gray) — SE
        ClanBank(-10, -6); // Kazan (brown/red) — SW

        // Four-school viewing box north of the arena (raised gallery).
        for (var x = -3; x <= 3; x++)
        {
            for (var y = 8; y <= 11; y++)
            {
                var edge = x is -3 or 3 || y is 8 or 11;
                var door = y == 8 && x is >= -1 and <= 1;
                if (edge && !door)
                {
                    Add(x, y, 0.5f, WorldTileTypes.WoodWall);
                }
                else
                {
                    Add(x, y, 0.5f, WorldTileTypes.WoodFloor);
                }
            }
        }

        // Gathering plaza south — open social / skirmish apron for all clans.
        for (var x = -4; x <= 4; x++)
        {
            for (var y = -12; y <= -8; y++)
            {
                Add(x, y, 0f, WorldTileTypes.StoneFloor);
            }
        }

        // Procession paths from Wei gate (east) and Floor gate (south plaza).
        for (var x = wallRadius; x <= wallRadius + 3; x++)
        {
            Add(x, 0, 0f, WorldTileTypes.WoodFloor);
        }

        for (var y = -wallRadius; y >= -7; y--)
        {
            Add(0, y, 0f, WorldTileTypes.WoodFloor);
        }

        // Festival staff cottages west of the grounds (night Sleep homes).
        list.AddRange(SacredValleyNpcCatalog.BuildFestivalHomes(zoneId));

        return list;
    }

    /// <summary>
    /// Aspect-matched Vital Aura landmarks for a Sacred Valley zone.
    /// </summary>
    public static IReadOnlyList<WorldAuraSource> BuildZoneAuraSources(string zoneId)
    {
        var def = Get(zoneId);
        if (def is null || string.Equals(def.ZoneId, Ids.Center, StringComparison.OrdinalIgnoreCase))
        {
            return Array.Empty<WorldAuraSource>();
        }

        var now = DateTime.UtcNow;
        var sources = new List<WorldAuraSource>();
        var aspects = def.PrimaryAuraAspects
            .Where(AuraAspects.IsValidWorldAura)
            .Select(AuraAspects.Normalize)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (aspects.Length == 0)
        {
            aspects = [AuraAspects.Force];
        }

        WorldAuraSource Make(string name, float x, float y, string aspect, string? secondary = null) => new()
        {
            Id = Guid.NewGuid(),
            ZoneId = def.ZoneId,
            Name = name,
            SourceKind = "Landmark",
            X = x,
            Y = y,
            Z = 0f,
            Aspect = aspect,
            SecondaryAspect = secondary,
            SecondaryRatio = secondary is null ? 0f : 0.40f,
            PeakDensity = def.Kind is SacredValleyZoneKind.Border or SacredValleyZoneKind.Festival ? 1.05f : 1.15f,
            PeakAmount = def.Kind is SacredValleyZoneKind.Border or SacredValleyZoneKind.Festival ? 1900f : 2100f,
            Radius = 6.5f,
            RegenPerSecond = 1.0f,
            IsActive = true,
            UpdatedAt = now
        };

        if (def.Kind == SacredValleyZoneKind.Festival)
        {
            // Wei-hosted Light/Dreams above the Orus arena; Force on the gathering plaza.
            sources.Add(Make("Orus Arena Heart", 0f, 0f, AuraAspects.Light, AuraAspects.Dreams));
            sources.Add(Make("Festival Gathering Aura", 0f, -10f, AuraAspects.Force, AuraAspects.Light));
            sources.Add(Make("School Gallery Halo", 0f, 9.5f, AuraAspects.Light, AuraAspects.Dreams));
            return sources;
        }

        sources.Add(Make($"{def.DisplayName} Heart", 6f, -4f, aspects[0], aspects.Length > 1 ? aspects[1] : null));
        sources.Add(Make($"{def.DisplayName} Outer Vein", -6f, 4f, aspects[^1], aspects.Length > 2 ? aspects[0] : null));

        if (def.Kind == SacredValleyZoneKind.Border && aspects.Length >= 2)
        {
            sources.Add(Make($"{def.DisplayName} Contested Aura", 0f, 0f, aspects[0], aspects[1]));
        }

        return sources;
    }
}
