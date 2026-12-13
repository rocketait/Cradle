using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Sacred Valley clan / school affiliation kinds selectable at character creation.
/// </summary>
public enum AffiliationKind
{
    Clan = 0,
    School = 1
}

/// <summary>
/// Data-driven Sacred Valley affiliation: madra Path Goal weights + signature technique blueprint ids.
/// Does not rewrite cultivation formulas — only seeds identity, Path Goal, and blueprint visibility.
/// </summary>
public sealed record AffiliationDefinition(
    string Id,
    string Name,
    AffiliationKind Kind,
    string PathName,
    string Summary,
    IReadOnlyDictionary<string, float> PathGoalWeights,
    IReadOnlyList<string> SignatureTechniqueIds,
    string PrimaryColor,
    string SecondaryColor);

/// <summary>
/// Catalog of Sacred Valley clans (Wei / Li / Kazan / clanless) and mountain schools
/// (Heaven's Glory / Golden Sword / Fallen Leaf / Holy Wind).
/// </summary>
public static class AffiliationCatalog
{
    public static class Ids
    {
        public const string Clanless = "clanless";
        public const string Wei = "wei";
        public const string Li = "li";
        public const string Kazan = "kazan";

        public const string HeavensGlory = "heavens-glory";
        public const string GoldenSword = "golden-sword";
        public const string FallenLeaf = "fallen-leaf";
        public const string HolyWind = "holy-wind";
    }

    public static IReadOnlyList<AffiliationDefinition> All { get; } =
    [
        // --- Clans ---
        new(
            Id: Ids.Clanless,
            Name: "Clanless",
            Kind: AffiliationKind.Clan,
            PathName: "Unaligned Path",
            Summary: "Outcast or unaffiliated. Pure Madra with no clan Path Goal — forge your own aspecting.",
            PathGoalWeights: new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase),
            SignatureTechniqueIds: [],
            PrimaryColor: "#9ca3af",
            SecondaryColor: "#e5e7eb"),

        new(
            Id: Ids.Wei,
            Name: "Wei Clan",
            Kind: AffiliationKind.Clan,
            PathName: "Path of the White Fox",
            Summary: "Purple & white. Light & Dreams Madra — illusions that twist light and sound. Revere Elder Whisper.",
            PathGoalWeights: new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
            {
                [AuraAspects.Light] = 0.55f,
                [AuraAspects.Dreams] = 0.45f
            },
            SignatureTechniqueIds:
            [
                "wei-foxfire-flash",
                "wei-whisper-veil",
                "wei-white-fox-mirage"
            ],
            PrimaryColor: "#a855f7",
            SecondaryColor: "#f8fafc"),

        new(
            Id: Ids.Li,
            Name: "Li Clan",
            Kind: AffiliationKind.Clan,
            PathName: "Path of the Serpent Tree",
            Summary: "Green & gray. Venom Madra — toxic techniques with serpent and tree symbolism.",
            PathGoalWeights: new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
            {
                [AuraAspects.Venom] = 1f
            },
            SignatureTechniqueIds:
            [
                "li-serpents-fang",
                "li-toxic-coil",
                "li-venom-orb"
            ],
            PrimaryColor: "#22c55e",
            SecondaryColor: "#6b7280"),

        new(
            Id: Ids.Kazan,
            Name: "Kazan Clan",
            Kind: AffiliationKind.Clan,
            PathName: "Path of the Mountain's Heart",
            Summary: "Brown & red. Earth Madra — stone walls, quakes, and forged stone beasts. Mining focus.",
            PathGoalWeights: new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
            {
                [AuraAspects.Earth] = 1f
            },
            SignatureTechniqueIds:
            [
                "kazan-stone-hammer",
                "kazan-titans-shell",
                "kazan-obsidian-bulwark",
                "kazan-tectonic-quake"
            ],
            PrimaryColor: "#92400e",
            SecondaryColor: "#dc2626"),

        // --- Schools ---
        new(
            Id: Ids.HeavensGlory,
            Name: "Heaven's Glory School",
            Kind: AffiliationKind.School,
            PathName: "Path of Heaven's Glory",
            Summary: "Mount Samara. Light & Heat Madra — burning beams and panes of golden glass.",
            PathGoalWeights: new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
            {
                [AuraAspects.Light] = 0.55f,
                [AuraAspects.Heat] = 0.45f
            },
            SignatureTechniqueIds:
            [
                "heavens-glory-beam",
                "heavens-glory-solar-cloak",
                "heavens-glory-golden-glass"
            ],
            PrimaryColor: "#fbbf24",
            SecondaryColor: "#f97316"),

        new(
            Id: Ids.GoldenSword,
            Name: "Golden Sword School",
            Kind: AffiliationKind.School,
            PathName: "Path of the Golden Sword",
            Summary: "Mount Venture. Sword Madra — goldsteel blades and close-combat enforcement.",
            PathGoalWeights: new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
            {
                [AuraAspects.Sword] = 1f
            },
            SignatureTechniqueIds:
            [
                "golden-sword-rippling",
                "golden-sword-dancers-grip",
                "golden-sword-spirit-blade"
            ],
            PrimaryColor: "#eab308",
            SecondaryColor: "#e2e8f0"),

        new(
            Id: Ids.FallenLeaf,
            Name: "Fallen Leaf School",
            Kind: AffiliationKind.School,
            PathName: "Path of the Fallen Leaf",
            Summary: "Yoma Mountain. Life Madra — spirit-fruits, sacred trees, and accelerated growth.",
            PathGoalWeights: new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
            {
                [AuraAspects.Life] = 1f
            },
            SignatureTechniqueIds:
            [
                "fallen-leaf-vital-pulse",
                "fallen-leaf-verdant-surge",
                "fallen-leaf-blossom"
            ],
            PrimaryColor: "#16a34a",
            SecondaryColor: "#a3e635"),

        new(
            Id: Ids.HolyWind,
            Name: "Holy Wind School",
            Kind: AffiliationKind.School,
            PathName: "Path of the Holy Wind",
            Summary: "The Greatfather. Wind, Light & Dreams — sudden storms and unnatural weather zones.",
            PathGoalWeights: new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
            {
                [AuraAspects.Wind] = 0.40f,
                [AuraAspects.Light] = 0.30f,
                [AuraAspects.Dreams] = 0.30f
            },
            SignatureTechniqueIds:
            [
                "holy-wind-gale-cutter",
                "holy-wind-whisper-step",
                "holy-wind-tempest-domain"
            ],
            PrimaryColor: "#38bdf8",
            SecondaryColor: "#c4b5fd")
    ];

    private static readonly Dictionary<string, AffiliationDefinition> ById =
        All.ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<AffiliationDefinition> Clans =>
        All.Where(a => a.Kind == AffiliationKind.Clan).ToArray();

    public static IReadOnlyList<AffiliationDefinition> Schools =>
        All.Where(a => a.Kind == AffiliationKind.School).ToArray();

    public static AffiliationDefinition? Get(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return ById.TryGetValue(id.Trim(), out var def) ? def : null;
    }

    public static bool IsValidClanId(string? id) =>
        Get(id) is { Kind: AffiliationKind.Clan };

    public static bool IsValidSchoolId(string? id) =>
        string.IsNullOrWhiteSpace(id) || Get(id) is { Kind: AffiliationKind.School };

    /// <summary>Clans available at character create (schools join mid-game).</summary>
    public static IReadOnlyList<string> StartingClanIds { get; } = [Ids.Wei, Ids.Li, Ids.Kazan];

    /// <summary>Relative weights: Wei-heavy, Li/Kazan still selectable.</summary>
    public static IReadOnlyDictionary<string, int> StartingClanWeights { get; } =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            [Ids.Wei] = 70,
            [Ids.Li] = 15,
            [Ids.Kazan] = 15
        };

    public static bool IsStartingClan(string? clanId) =>
        !string.IsNullOrWhiteSpace(clanId) &&
        StartingClanIds.Any(id => string.Equals(id, clanId.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Resolves create-time clan: explicit Wei/Li/Kazan kept; blank/clanless rolls Wei-weighted;
    /// other clans rejected (null).
    /// </summary>
    public static string? ResolveStartingClanId(string? requestedClanId, Random? rng = null)
    {
        if (!string.IsNullOrWhiteSpace(requestedClanId) &&
            !string.Equals(requestedClanId.Trim(), Ids.Clanless, StringComparison.OrdinalIgnoreCase))
        {
            return IsStartingClan(requestedClanId) ? NormalizeClanId(requestedClanId) : null;
        }

        rng ??= Random.Shared;
        var total = StartingClanWeights.Values.Sum();
        var roll = rng.Next(0, Math.Max(1, total));
        var cursor = 0;
        foreach (var id in StartingClanIds)
        {
            cursor += StartingClanWeights[id];
            if (roll < cursor)
            {
                return id;
            }
        }

        return Ids.Wei;
    }

    /// <summary>
    /// Normalizes clan selection. Null/blank → clanless. Invalid ids return null (caller should reject).
    /// </summary>
    public static string? NormalizeClanId(string? clanId)
    {
        if (string.IsNullOrWhiteSpace(clanId))
        {
            return Ids.Clanless;
        }

        var def = Get(clanId);
        return def is { Kind: AffiliationKind.Clan } ? def.Id : null;
    }

    /// <summary>
    /// Normalizes optional school selection. Blank stays null (no school). Invalid ids return false via out.
    /// </summary>
    public static bool TryNormalizeSchoolId(string? schoolId, out string? normalized)
    {
        normalized = null;
        if (string.IsNullOrWhiteSpace(schoolId))
        {
            return true;
        }

        var def = Get(schoolId);
        if (def is not { Kind: AffiliationKind.School })
        {
            return false;
        }

        normalized = def.Id;
        return true;
    }

    /// <summary>
    /// Merges Path Goal weights from clan + school (school overlays / blends with clan).
    /// Empty when clanless with no school.
    /// </summary>
    public static Dictionary<string, float> ResolvePathGoalWeights(string? clanId, string? schoolId)
    {
        var merged = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        void BlendIn(AffiliationDefinition? def, float scale)
        {
            if (def is null || def.PathGoalWeights.Count == 0)
            {
                return;
            }

            foreach (var (aspect, weight) in def.PathGoalWeights)
            {
                if (!AuraAspects.IsValid(aspect) || weight <= 0f)
                {
                    continue;
                }

                var key = AuraAspects.Normalize(aspect);
                merged[key] = merged.GetValueOrDefault(key) + weight * scale;
            }
        }

        var clan = Get(clanId);
        var school = Get(schoolId);

        // Clanless alone → no goal. Clan + school → blend (clan 55%, school 45%). School-only → school 100%.
        if (clan is { PathGoalWeights.Count: > 0 } && school is { PathGoalWeights.Count: > 0 })
        {
            BlendIn(clan, 0.55f);
            BlendIn(school, 0.45f);
        }
        else
        {
            BlendIn(clan, 1f);
            BlendIn(school, 1f);
        }

        if (merged.Count == 0)
        {
            return merged;
        }

        // Serialize → Parse reuses CoreAspectMix normalization (sum to 1.0).
        return CoreAspectMix.Parse(CoreAspectMix.Serialize(merged));
    }

    public static string? BuildPathGoalJson(string? clanId, string? schoolId)
    {
        var weights = ResolvePathGoalWeights(clanId, schoolId);
        return weights.Count == 0 ? null : CoreAspectMix.Serialize(weights);
    }

    /// <summary>
    /// Signature technique blueprint ids unlocked by clan and/or school (deduped).
    /// </summary>
    public static IReadOnlyList<string> ResolveSignatureTechniqueIds(string? clanId, string? schoolId)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var clan = Get(clanId);
        var school = Get(schoolId);

        if (clan is not null)
        {
            foreach (var id in clan.SignatureTechniqueIds)
            {
                ids.Add(id);
            }
        }

        if (school is not null)
        {
            foreach (var id in school.SignatureTechniqueIds)
            {
                ids.Add(id);
            }
        }

        return ids.ToArray();
    }
}
