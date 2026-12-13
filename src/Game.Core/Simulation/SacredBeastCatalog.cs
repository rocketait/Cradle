using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Sacred beasts: some (not all) can be tamed into PackAnimal companions after near-defeat + gift,
/// or through repeated kindness gifts without finishing them off.
/// </summary>
public static class SacredBeastCatalog
{
    public const string WindFoxTemplate = "sacred-wind-fox";
    public const string StoneLizardTemplate = "sacred-stone-lizard";
    public const string BeastTreatId = "beast-treat";

    public static readonly Guid WindFoxId = Guid.Parse("a1000001-0000-4000-8000-000000000021");
    public static readonly Guid StoneLizardId = Guid.Parse("a1000001-0000-4000-8000-000000000022");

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
            Greeting: "Stone-scaled and stubborn — this one will not kneel.")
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
            MakeBeast(WindFoxId, fox, zoneId, -6.5f, 8.5f, 0f),
            MakeBeast(StoneLizardId, lizard, zoneId, 14.5f, 6.5f, 0f)
        ];
    }

    private static NpcDefinition MakeBeast(
        Guid id,
        BeastSpec spec,
        string zoneId,
        float x,
        float y,
        float z) =>
        new(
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
