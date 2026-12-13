using System.Text.Json;
using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Climb-first rune roles: learn/draw madra glyphs on a flat page (no paper doll).
/// Discovery is anti-wiki — starter keep-away is free; others unlock via practice / craft / teaches.
/// </summary>
public static class RuneCatalog
{
    public static class Roles
    {
        public const string KeepAway = "keep-away";
        public const string Straighten = "straighten";
        public const string Linking = "linking";
        public const string Ward = "ward";
        public const string Focus = "focus";
    }

    public const string BlankRunePlateId = "blank-rune-plate";
    public const string InscribedKeepAwayId = "rune-keep-away";
    public const string InscribedStraightenId = "rune-straighten";
    public const string InscribedLinkingId = "rune-linking";
    public const string InscribedWardId = "rune-ward";
    public const string InscribedFocusId = "rune-focus";

    public sealed record RuneDefinition(
        string Id,
        string Name,
        string Role,
        string Description,
        string InscribedItemId,
        IReadOnlyList<PathPoint> CanonicalPoints,
        float SoftGateSkillLevel = 1f,
        bool StarterKnown = false,
        int SortOrder = 0);

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    private static readonly RuneDefinition[] Runes =
    [
        new(
            Id: "rune-keep-away",
            Name: "Keep-Away Sigil",
            Role: Roles.KeepAway,
            Description: "Push soft vermin and pests back a pace. First lesson every valley scribe learns.",
            InscribedItemId: InscribedKeepAwayId,
            CanonicalPoints: BoxPath(-0.55f, -0.55f, 0.55f, 0.55f),
            SoftGateSkillLevel: 1f,
            StarterKnown: true,
            SortOrder: 10),
        new(
            Id: "rune-straighten",
            Name: "Straighten Mark",
            Role: Roles.Straighten,
            Description: "Urge warped wood and soft metal toward true. Carpentry and smithing love this mark.",
            InscribedItemId: InscribedStraightenId,
            CanonicalPoints: LinePath(-0.7f, 0f, 0.7f, 0f),
            SoftGateSkillLevel: 2f,
            SortOrder: 20),
        new(
            Id: "rune-linking",
            Name: "Linking Seal",
            Role: Roles.Linking,
            Description: "Bind form to gem — the soulsmith's clasp. Without it, remnant matter will not take.",
            InscribedItemId: InscribedLinkingId,
            CanonicalPoints: LinkPath(),
            SoftGateSkillLevel: 3f,
            SortOrder: 30),
        new(
            Id: "rune-ward",
            Name: "Ward Knot",
            Role: Roles.Ward,
            Description: "A denser keep-away for doorways and chests. Costs more madra to hold.",
            InscribedItemId: InscribedWardId,
            CanonicalPoints: BoxPath(-0.4f, -0.4f, 0.4f, 0.4f).Concat(BoxPath(-0.65f, -0.65f, 0.65f, 0.65f)).ToArray(),
            SoftGateSkillLevel: 5f,
            SortOrder: 40),
        new(
            Id: "rune-focus",
            Name: "Focus Spiral",
            Role: Roles.Focus,
            Description: "Steady madra flow while working a forge or scribe desk. Soft channeling aid.",
            InscribedItemId: InscribedFocusId,
            CanonicalPoints: SpiralPath(),
            SoftGateSkillLevel: 4f,
            SortOrder: 50)
    ];

    private static readonly Dictionary<string, RuneDefinition> ById =
        Runes.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<RuneDefinition> All => Runes;

    public static RuneDefinition? GetById(string? id) =>
        !string.IsNullOrWhiteSpace(id) && ById.TryGetValue(id.Trim(), out var def) ? def : null;

    public static HashSet<string> ParseDiscoveredIds(string? json) => DiscoveryArts.ParseIds(json);

    public static string SerializeDiscoveredIds(IEnumerable<string> ids) => DiscoveryArts.SerializeIds(ids);

    public static bool IsKnown(PlayerCharacter character, string runeId)
    {
        var def = GetById(runeId);
        if (def is null)
        {
            return false;
        }

        if (def.StarterKnown)
        {
            return true;
        }

        return ParseDiscoveredIds(character.DiscoveredRuneIdsJson).Contains(runeId);
    }

    public static IReadOnlyList<RuneDefinition> GetKnownRunes(PlayerCharacter character, bool revealAll = false)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (revealAll)
        {
            return Runes.OrderBy(r => r.SortOrder).ToArray();
        }

        SkillCatalog.EnsurePlayerSkills(character);
        var level = SkillRules.GetSkillValue(character, SkillCatalog.Ids.RuneCrafting);
        return Runes
            .Where(r => IsKnown(character, r.Id) && level + 0.001f >= r.SoftGateSkillLevel)
            .OrderBy(r => r.SortOrder)
            .ToArray();
    }

    public static bool TryDiscover(PlayerCharacter character, string runeId)
    {
        ArgumentNullException.ThrowIfNull(character);
        var def = GetById(runeId);
        if (def is null || def.StarterKnown)
        {
            return false;
        }

        var set = ParseDiscoveredIds(character.DiscoveredRuneIdsJson);
        if (!set.Add(def.Id))
        {
            return false;
        }

        character.DiscoveredRuneIdsJson = SerializeDiscoveredIds(set);
        return true;
    }

    /// <summary>
    /// Scores a freehand path against the canonical stroke (0..100). Used by the flat Runes page.
    /// </summary>
    public static float ScorePath(RuneDefinition rune, IReadOnlyList<PathPoint> drawn)
    {
        ArgumentNullException.ThrowIfNull(rune);
        if (drawn is null || drawn.Count < 2 || rune.CanonicalPoints.Count < 2)
        {
            return 0f;
        }

        var sample = PlayerTechnique.ResampleUniformByArcLength(drawn, 24);
        var canon = PlayerTechnique.ResampleUniformByArcLength(rune.CanonicalPoints, 24);
        if (sample.Count < 2 || canon.Count < 2)
        {
            return 0f;
        }

        var n = Math.Min(sample.Count, canon.Count);
        var err = 0f;
        for (var i = 0; i < n; i++)
        {
            var dx = sample[i].X - canon[i].X;
            var dy = sample[i].Y - canon[i].Y;
            err += MathF.Sqrt(dx * dx + dy * dy);
        }

        var avg = err / n;
        return Math.Clamp(100f - avg * 120f, 0f, 100f);
    }

    public static IReadOnlyList<ItemDefinition> BuildItemDefinitions() =>
    [
        new ItemDefinition
        {
            Id = BlankRunePlateId,
            Name = "Blank Rune Plate",
            Description = "Smooth slate ready for madra inscription. Draw on the Runes page, then craft the seal.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 1,
            Weight = 0.35f,
            MaxStack = 20,
            IconGlyph = "□",
            ColorHex = "#94a3b8"
        },
        MakeInscribed(InscribedKeepAwayId, "Keep-Away Rune", "Inscribed keep-away sigil. Soft pest ward when placed or held."),
        MakeInscribed(InscribedStraightenId, "Straighten Rune", "Inscribed straighten mark for timber and soft metal work."),
        MakeInscribed(InscribedLinkingId, "Linking Rune", "Soulsmith clasp — required to bind technique forms into tools."),
        MakeInscribed(InscribedWardId, "Ward Rune", "Heavier doorway ward knot."),
        MakeInscribed(InscribedFocusId, "Focus Rune", "Spiral that steadies forge and scribe work.")
    ];

    private static ItemDefinition MakeInscribed(string id, string name, string description) => new()
    {
        Id = id,
        Name = name,
        Description = description,
        Category = "Rune",
        SizeCategory = ItemSizeCategories.Tiny,
        Bulk = 1,
        Weight = 0.2f,
        MaxStack = 10,
        IconGlyph = "※",
        ColorHex = "#38bdf8"
    };

    private static PathPoint[] BoxPath(float x0, float y0, float x1, float y1) =>
    [
        new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1), new(x0, y0)
    ];

    private static PathPoint[] LinePath(float x0, float y0, float x1, float y1) =>
    [
        new(x0, y0), new(x1, y1)
    ];

    private static PathPoint[] LinkPath() =>
    [
        new(-0.55f, -0.2f), new(-0.2f, 0.35f), new(0.2f, -0.35f), new(0.55f, 0.2f)
    ];

    private static PathPoint[] SpiralPath()
    {
        var pts = new List<PathPoint>(16);
        for (var i = 0; i < 16; i++)
        {
            var t = i / 15f;
            var ang = t * MathF.PI * 2.4f;
            var r = 0.15f + t * 0.5f;
            pts.Add(new PathPoint(MathF.Cos(ang) * r, MathF.Sin(ang) * r));
        }

        return pts.ToArray();
    }
}
