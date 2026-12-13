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
    Border = 3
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
            ConnectedZoneIds: [Ids.Center, Ids.Wei, Ids.Li, Ids.BorderYoma, Ids.BorderSamara, Ids.BorderGreatfather, Ids.BorderVenture],
            LandmarkScale: 0.75f),

        new(
            ZoneId: Ids.Wei,
            DisplayName: "Wei Clan Lands",
            Kind: SacredValleyZoneKind.Clan,
            Summary: "NE valley floor between Yoma and Samara — Path of the White Fox.",
            AffiliationId: AffiliationCatalog.Ids.Wei,
            PrimaryAuraAspects: [AuraAspects.Light, AuraAspects.Dreams],
            ConnectedZoneIds: [Ids.Floor, Ids.BorderYoma, Ids.BorderSamara, Ids.FallenLeaf, Ids.HeavensGlory],
            LandmarkScale: 0.85f),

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

        // Clan/school settlements also get cottage homes for night Sleep duties.
        if (def.Kind is SacredValleyZoneKind.Clan or SacredValleyZoneKind.School)
        {
            list.AddRange(SacredValleyNpcCatalog.BuildSettlementHomes(def.ZoneId));
        }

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
            PeakDensity = def.Kind == SacredValleyZoneKind.Border ? 1.05f : 1.15f,
            PeakAmount = def.Kind == SacredValleyZoneKind.Border ? 1900f : 2100f,
            Radius = 6.5f,
            RegenPerSecond = 1.0f,
            IsActive = true,
            UpdatedAt = now
        };

        sources.Add(Make($"{def.DisplayName} Heart", 6f, -4f, aspects[0], aspects.Length > 1 ? aspects[1] : null));
        sources.Add(Make($"{def.DisplayName} Outer Vein", -6f, 4f, aspects[^1], aspects.Length > 2 ? aspects[0] : null));

        if (def.Kind == SacredValleyZoneKind.Border && aspects.Length >= 2)
        {
            sources.Add(Make($"{def.DisplayName} Contested Aura", 0f, 0f, aspects[0], aspects[1]));
        }

        return sources;
    }
}
