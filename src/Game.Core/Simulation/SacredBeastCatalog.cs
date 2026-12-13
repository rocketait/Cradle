using Game.Core.Models;
using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Sacred beasts: some (not all) can be tamed into PackAnimal companions after near-defeat + gift,
/// or through repeated kindness gifts without finishing them off.
/// </summary>
public static class SacredBeastCatalog
{
    public const string WindFoxTemplate = "sacred-wind-fox";
    public const string StoneLizardTemplate = "sacred-stone-lizard";
    public const string DreamFoxTemplate = "sacred-dream-fox";
    public const string RoadSerpentTemplate = "sacred-road-serpent";
    public const string BeastTreatId = "beast-treat";

    public static readonly Guid WindFoxId = Guid.Parse("a1000001-0000-4000-8000-000000000021");
    public static readonly Guid StoneLizardId = Guid.Parse("a1000001-0000-4000-8000-000000000022");
    public static readonly Guid WeiDreamFoxAId = Guid.Parse("a2000001-0000-4000-8000-000000000081");
    public static readonly Guid WeiDreamFoxBId = Guid.Parse("a2000001-0000-4000-8000-000000000082");
    public static readonly Guid WeiDreamFoxCId = Guid.Parse("a2000001-0000-4000-8000-000000000083");
    public static readonly Guid WeiForestHareAId = Guid.Parse("a2000001-0000-4000-8000-000000000084");
    public static readonly Guid WeiForestHareBId = Guid.Parse("a2000001-0000-4000-8000-000000000085");
    public static readonly Guid WeiForestHareCId = Guid.Parse("a2000001-0000-4000-8000-000000000086");

    // Path-network wildlife (a4… range; not all tameable — harder farther from clan hearts).
    public static readonly Guid FloorHareAId = Guid.Parse("a4000001-0000-4000-8000-000000000011");
    public static readonly Guid FloorHareBId = Guid.Parse("a4000001-0000-4000-8000-000000000012");
    public static readonly Guid FloorWindFoxId = Guid.Parse("a4000001-0000-4000-8000-000000000013");
    public static readonly Guid LiRoadHareId = Guid.Parse("a4000001-0000-4000-8000-000000000014");
    public static readonly Guid LiRoadSerpentId = Guid.Parse("a4000001-0000-4000-8000-000000000015");
    public static readonly Guid KazanRoadLizardId = Guid.Parse("a4000001-0000-4000-8000-000000000016");
    public static readonly Guid YomaBorderLizardId = Guid.Parse("a4000001-0000-4000-8000-000000000017");
    public static readonly Guid SamaraBorderLizardId = Guid.Parse("a4000001-0000-4000-8000-000000000018");
    public static readonly Guid GreatfatherSerpentId = Guid.Parse("a4000001-0000-4000-8000-000000000019");
    public static readonly Guid VentureBorderLizardId = Guid.Parse("a4000001-0000-4000-8000-00000000001a");
    public static readonly Guid SchoolApproachLizardId = Guid.Parse("a4000001-0000-4000-8000-00000000001b");

    public sealed record BeastSpec(
        string TemplateId,
        string Name,
        bool CanBeTamed,
        string? CompanionHaulerProfile,
        string PreferredGiftItemId,
        float GiftTameHealthRatioMax,
        int KindnessGiftsRequired,
        float MaxHealth,
        string IconGlyph,
        string ColorHex,
        string Greeting);

    private static readonly BeastSpec[] Specs =
    [
        new(
            TemplateId: WindFoxTemplate,
            Name: "Valley Wind Fox",
            CanBeTamed: true,
            CompanionHaulerProfile: HaulerMobilityProfiles.TamedWindFox,
            PreferredGiftItemId: BeastTreatId,
            GiftTameHealthRatioMax: 0.28f,
            KindnessGiftsRequired: 3,
            MaxHealth: 55f,
            IconGlyph: "🦊",
            ColorHex: "#67e8f9",
            Greeting: "The fox watches. Soft eyes, sharper teeth."),
        new(
            TemplateId: StoneLizardTemplate,
            Name: "Ridge Stone Lizard",
            CanBeTamed: false,
            CompanionHaulerProfile: null,
            PreferredGiftItemId: BeastTreatId,
            GiftTameHealthRatioMax: 0f,
            KindnessGiftsRequired: 99,
            MaxHealth: 90f,
            IconGlyph: "🦎",
            ColorHex: "#a3e635",
            Greeting: "Stone-scaled and stubborn — this one will not kneel."),
        new(
            TemplateId: DreamFoxTemplate,
            Name: "Wei Dream Fox",
            CanBeTamed: true,
            CompanionHaulerProfile: HaulerMobilityProfiles.TamedWindFox,
            PreferredGiftItemId: BeastTreatId,
            GiftTameHealthRatioMax: 0.32f,
            KindnessGiftsRequired: 2,
            MaxHealth: 42f,
            IconGlyph: "🦊",
            ColorHex: "#e9d5ff",
            Greeting: "Pale foxes drift the Wei woods — soft as dream, sharp if cornered."),
        new(
            TemplateId: RoadSerpentTemplate,
            Name: "Road Serpent",
            CanBeTamed: false,
            CompanionHaulerProfile: null,
            PreferredGiftItemId: BeastTreatId,
            GiftTameHealthRatioMax: 0f,
            KindnessGiftsRequired: 99,
            MaxHealth: 75f,
            IconGlyph: "🐍",
            ColorHex: "#4ade80",
            Greeting: "Venom coils on the Dragon River roads — this one will not take a master.")
    ];

    private static readonly Dictionary<string, BeastSpec> ByTemplate =
        Specs.ToDictionary(s => s.TemplateId, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<BeastSpec> All => Specs;

    public static BeastSpec? GetByTemplate(string? templateId) =>
        !string.IsNullOrWhiteSpace(templateId) && ByTemplate.TryGetValue(templateId.Trim(), out var s)
            ? s
            : null;

    public static bool IsSacredBeastRole(string? role) =>
        string.Equals(role, NpcRoles.SacredBeast, StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<NpcDefinition> BuildStarterBeasts(string zoneId = "StartingValley_Center")
    {
        var fox = GetByTemplate(WindFoxTemplate)!;
        var lizard = GetByTemplate(StoneLizardTemplate)!;
        return
        [
            MakeBeast(WindFoxId, fox, zoneId, -6.5f, 8.5f),
            MakeBeast(StoneLizardId, lizard, zoneId, 14.5f, 6.5f)
        ];
    }

    /// <summary>
    /// Soft Wei forest wildlife — dream foxes + hares around the village ring (clan-heart danger stays low).
    /// </summary>
    public static IReadOnlyList<NpcDefinition> BuildWeiWildlife()
    {
        const string zone = SacredValleyZoneCatalog.Ids.Wei;
        var dream = GetByTemplate(DreamFoxTemplate)!;
        return
        [
            MakeBeast(WeiDreamFoxAId, dream, zone, -14f, 6f),
            MakeBeast(WeiDreamFoxBId, dream, zone, 15f, -8f),
            MakeBeast(WeiDreamFoxCId, dream, zone, 12f, 14f),
            MakeHare(WeiForestHareAId, zone, -16f, -4f),
            MakeHare(WeiForestHareBId, zone, 16f, 4f),
            MakeHare(WeiForestHareCId, zone, -12f, 16f)
        ];
    }

    /// <summary>
    /// Path-network wildlife — soft near clan road mouths; harder / untameable on borders &amp; school approaches.
    /// Sparse near Wei (net care). Zone danger multipliers still scale HP/damage in TickEngine.
    /// </summary>
    public static IReadOnlyList<NpcDefinition> BuildPathNetworkWildlife()
    {
        var fox = GetByTemplate(WindFoxTemplate)!;
        var lizard = GetByTemplate(StoneLizardTemplate)!;
        var serpent = GetByTemplate(RoadSerpentTemplate)!;
        return
        [
            // Floor hub — mild
            MakeHare(FloorHareAId, SacredValleyZoneCatalog.Ids.Floor, 4f, 8f),
            MakeHare(FloorHareBId, SacredValleyZoneCatalog.Ids.Floor, -6f, -5f),
            MakeBeast(FloorWindFoxId, fox, SacredValleyZoneCatalog.Ids.Floor, 8f, -4f),
            // Li south approach — hare soft, serpent farther out (untameable)
            MakeHare(LiRoadHareId, SacredValleyZoneCatalog.Ids.Li, 2f, -16f),
            MakeBeast(LiRoadSerpentId, serpent, SacredValleyZoneCatalog.Ids.Li, -4f, -18f),
            // Kazan Venture road — untameable stone lizard
            MakeBeast(KazanRoadLizardId, lizard, SacredValleyZoneCatalog.Ids.Kazan, 3f, 14f),
            // Borders — harder
            MakeBeast(YomaBorderLizardId, lizard, SacredValleyZoneCatalog.Ids.BorderYoma, 4f, 4f),
            MakeBeast(SamaraBorderLizardId, lizard, SacredValleyZoneCatalog.Ids.BorderSamara, -5f, 3f),
            MakeBeast(GreatfatherSerpentId, serpent, SacredValleyZoneCatalog.Ids.BorderGreatfather, 3f, -4f),
            MakeBeast(VentureBorderLizardId, lizard, SacredValleyZoneCatalog.Ids.BorderVenture, -4f, -5f),
            // School approach — toughest local fauna
            MakeBeast(SchoolApproachLizardId, lizard, SacredValleyZoneCatalog.Ids.GoldenSword, 2f, -8f)
        ];
    }

    private static float GroundZ(string zoneId, float x, float y) =>
        MathF.Round(TerrainHeightmap.EvaluateBaseZ(zoneId, x, y), 3);

    private static NpcDefinition MakeBeast(
        Guid id,
        BeastSpec spec,
        string zoneId,
        float x,
        float y)
    {
        var z = GroundZ(zoneId, x, y);
        return new(
            Id: id,
            TemplateId: spec.TemplateId,
            Name: spec.Name,
            Role: NpcRoles.SacredBeast,
            ZoneId: zoneId,
            HomeX: x,
            HomeY: y,
            HomeZ: z,
            MaxHealth: spec.MaxHealth,
            IsHostile: true,
            CanTalk: false,
            OffersShop: false,
            ShopId: null,
            OfferedQuestIds: [],
            Schedule: [new NpcScheduleEntry(0f, 24f, NpcDutyKinds.Idle, x, y, z)],
            Greeting: spec.Greeting,
            IconGlyph: spec.IconGlyph,
            ColorHex: spec.ColorHex);
    }

    private static NpcDefinition MakeHare(Guid id, string zoneId, float x, float y)
    {
        var z = GroundZ(zoneId, x, y);
        return new(
            Id: id,
            TemplateId: "wei-forest-hare",
            Name: "Forest Hare",
            Role: NpcRoles.Vermin,
            ZoneId: zoneId,
            HomeX: x,
            HomeY: y,
            HomeZ: z,
            MaxHealth: 18f,
            IsHostile: true,
            CanTalk: false,
            OffersShop: false,
            ShopId: null,
            OfferedQuestIds: [],
            Schedule: [new NpcScheduleEntry(0f, 24f, NpcDutyKinds.Idle, x, y, z)],
            Greeting: string.Empty,
            IconGlyph: "🐇",
            ColorHex: "#d6d3d1");
    }

    /// <summary>
    /// Evaluates whether a gift can tame this beast now.
    /// Near-defeat gift OR enough prior kindness gifts (without killing).
    /// </summary>
    public static bool TryEvaluateTame(
        BeastSpec spec,
        NpcActor beast,
        string giftItemId,
        int kindnessGiftCountTowardPlayer,
        out string failureReason)
    {
        failureReason = string.Empty;
        if (!spec.CanBeTamed || string.IsNullOrWhiteSpace(spec.CompanionHaulerProfile))
        {
            failureReason = $"{beast.Name} cannot be tamed.";
            return false;
        }

        if (!string.Equals(giftItemId, spec.PreferredGiftItemId, StringComparison.OrdinalIgnoreCase))
        {
            failureReason = $"{beast.Name} sniffs the offering and turns away.";
            return false;
        }

        var ratio = beast.MaxHealth > 0.01f ? beast.Health / beast.MaxHealth : 1f;
        var nearDefeat = ratio > 0.05f && ratio <= spec.GiftTameHealthRatioMax;
        var kindEnough = kindnessGiftCountTowardPlayer + 1 >= spec.KindnessGiftsRequired;
        if (!nearDefeat && !kindEnough)
        {
            failureReason =
                $"{beast.Name} is not ready — wear it down carefully, or keep offering kindness ({kindnessGiftCountTowardPlayer}/{spec.KindnessGiftsRequired}).";
            return false;
        }

        return true;
    }
}
