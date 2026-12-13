using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Starter-valley NPC roster with duty schedules. Seeded into TickEngine memory (SQL may later promote).
/// </summary>
public static class NpcCatalog
{
    public static readonly Guid ElderMiraId = Guid.Parse("a1000001-0000-4000-8000-000000000001");
    public static readonly Guid FarmerHaoId = Guid.Parse("a1000001-0000-4000-8000-000000000002");
    public static readonly Guid CrafterLinId = Guid.Parse("a1000001-0000-4000-8000-000000000003");
    public static readonly Guid GuardShenId = Guid.Parse("a1000001-0000-4000-8000-000000000004");
    public static readonly Guid MerchantWeiId = Guid.Parse("a1000001-0000-4000-8000-000000000005");
    public static readonly Guid RatOneId = Guid.Parse("a1000001-0000-4000-8000-000000000011");
    public static readonly Guid RatTwoId = Guid.Parse("a1000001-0000-4000-8000-000000000012");
    public static readonly Guid RatThreeId = Guid.Parse("a1000001-0000-4000-8000-000000000013");

    public const string ElderMiraTemplate = "elder-mira";
    public const string FarmerHaoTemplate = "farmer-hao";
    public const string CrafterLinTemplate = "crafter-lin";
    public const string GuardShenTemplate = "guard-shen";
    public const string MerchantWeiTemplate = "merchant-wei";
    public const string ValleyRatTemplate = "valley-rat";

    /// <summary>Sacred Pavilion + courtyard home zone that guards protect.</summary>
    public static readonly GuardHomeZone SacredPavilionHome = new(
        ZoneId: "StartingValley_Center",
        MinX: 2.5f,
        MaxX: 11.5f,
        MinY: -9.5f,
        MaxY: 0.5f,
        MinZ: -1.5f,
        MaxZ: 2.5f);

    public static IReadOnlyList<NpcDefinition> BuildStarterValleyNpcs(string zoneId = "StartingValley_Center") =>
    [
        new NpcDefinition(
            Id: ElderMiraId,
            TemplateId: ElderMiraTemplate,
            Name: "Elder Mira",
            Role: NpcRoles.Villager,
            ZoneId: zoneId,
            HomeX: 4.5f,
            HomeY: 1.2f,
            HomeZ: 0f,
            MaxHealth: 80f,
            IsHostile: false,
            CanTalk: true,
            OffersShop: false,
            ShopId: null,
            OfferedQuestIds: [QuestCatalog.QuietKindlingId],
            Schedule:
            [
                new NpcScheduleEntry(6f, 20f, NpcDutyKinds.Idle, 4.5f, 1.2f),
                new NpcScheduleEntry(20f, 6f, NpcDutyKinds.Sleep, 4.5f, 1.2f)
            ],
            Greeting: "The valley is quiet these days. Kindness still matters, even when no one is watching.",
            IconGlyph: "👵",
            ColorHex: "#fcd34d"),

        new NpcDefinition(
            Id: FarmerHaoId,
            TemplateId: FarmerHaoTemplate,
            Name: "Farmer Hao",
            Role: NpcRoles.Farmer,
            ZoneId: zoneId,
            HomeX: 1.5f,
            HomeY: 2.5f,
            HomeZ: 0f,
            MaxHealth: 70f,
            IsHostile: false,
            CanTalk: true,
            OffersShop: false,
            ShopId: null,
            OfferedQuestIds: [],
            Schedule:
            [
                new NpcScheduleEntry(5f, 18f, NpcDutyKinds.Farm, 0.5f, 3.5f),
                new NpcScheduleEntry(18f, 5f, NpcDutyKinds.Sleep, 1.5f, 2.5f)
            ],
            Greeting: "Soil remembers patience. So should Sacred Artists.",
            IconGlyph: "🧑‍🌾",
            ColorHex: "#86efac"),

        new NpcDefinition(
            Id: CrafterLinId,
            TemplateId: CrafterLinTemplate,
            Name: "Crafter Lin",
            Role: NpcRoles.Crafter,
            ZoneId: zoneId,
            HomeX: 13.5f,
            HomeY: -4.5f,
            HomeZ: 0f,
            MaxHealth: 75f,
            IsHostile: false,
            CanTalk: true,
            OffersShop: false,
            ShopId: null,
            OfferedQuestIds: [],
            Schedule:
            [
                new NpcScheduleEntry(7f, 19f, NpcDutyKinds.Craft, 13.5f, -4.5f),
                new NpcScheduleEntry(19f, 7f, NpcDutyKinds.Sleep, 13.5f, -4.5f)
            ],
            Greeting: "Stations make honest work faster. Hands still teach the craft.",
            IconGlyph: "🛠️",
            ColorHex: "#fdba74"),

        new NpcDefinition(
            Id: GuardShenId,
            TemplateId: GuardShenTemplate,
            Name: "Guard Shen",
            Role: NpcRoles.Guard,
            ZoneId: zoneId,
            HomeX: 7.5f,
            HomeY: -0.5f,
            HomeZ: 0f,
            MaxHealth: 120f,
            IsHostile: false,
            CanTalk: true,
            OffersShop: false,
            ShopId: null,
            OfferedQuestIds: [QuestCatalog.CellarRatsId],
            Schedule:
            [
                new NpcScheduleEntry(0f, 8f, NpcDutyKinds.Patrol, 4f, -2f),
                new NpcScheduleEntry(8f, 16f, NpcDutyKinds.GuardPost, 7.5f, -0.5f),
                new NpcScheduleEntry(16f, 24f, NpcDutyKinds.Patrol, 10f, -8f)
            ],
            Greeting: "The pavilion is home to these folk. Break their walls and you answer to me.",
            IconGlyph: "🛡️",
            ColorHex: "#93c5fd"),

        new NpcDefinition(
            Id: MerchantWeiId,
            TemplateId: MerchantWeiTemplate,
            Name: "Merchant Wei",
            Role: NpcRoles.Merchant,
            ZoneId: zoneId,
            HomeX: 12.5f,
            HomeY: -1.5f,
            HomeZ: 0f,
            MaxHealth: 65f,
            IsHostile: false,
            CanTalk: true,
            OffersShop: true,
            ShopId: ShopCatalog.ValleyStallId,
            OfferedQuestIds: [QuestCatalog.MarketFiberId],
            Schedule:
            [
                new NpcScheduleEntry(7f, 21f, NpcDutyKinds.Shop, 12.5f, -1.5f),
                new NpcScheduleEntry(21f, 7f, NpcDutyKinds.Sleep, 12.5f, -1.5f)
            ],
            Greeting: "Scales for goods, goods for scales. Fair trade keeps the valley fed.",
            IconGlyph: "🏪",
            ColorHex: "#c4b5fd"),

        // Hostile vermin for the cellar kill quest (near south cellar stairs).
        CreateRat(RatOneId, zoneId, 3.5f, -7.5f, -1f),
        CreateRat(RatTwoId, zoneId, 4.2f, -8.2f, -1f),
        CreateRat(RatThreeId, zoneId, 2.8f, -6.8f, -1f)
    ];

    private static NpcDefinition CreateRat(Guid id, string zoneId, float x, float y, float z) =>
        new(
            Id: id,
            TemplateId: ValleyRatTemplate,
            Name: "Valley Rat",
            Role: NpcRoles.Vermin,
            ZoneId: zoneId,
            HomeX: x,
            HomeY: y,
            HomeZ: z,
            MaxHealth: 28f,
            IsHostile: true,
            CanTalk: false,
            OffersShop: false,
            ShopId: null,
            OfferedQuestIds: [],
            Schedule:
            [
                new NpcScheduleEntry(0f, 24f, NpcDutyKinds.Idle, x, y, z)
            ],
            Greeting: string.Empty,
            IconGlyph: "🐀",
            ColorHex: "#a8a29e");

    public static NpcActor CreateActor(NpcDefinition def) => new()
    {
        Id = def.Id,
        TemplateId = def.TemplateId,
        Name = def.Name,
        Role = def.Role,
        ZoneId = def.ZoneId,
        X = def.HomeX,
        Y = def.HomeY,
        Z = def.HomeZ,
        HomeX = def.HomeX,
        HomeY = def.HomeY,
        HomeZ = def.HomeZ,
        FacingX = 0f,
        FacingY = 1f,
        Health = def.MaxHealth,
        MaxHealth = def.MaxHealth,
        IsHostile = def.IsHostile,
        CanTalk = def.CanTalk,
        OffersShop = def.OffersShop,
        ShopId = def.ShopId,
        OfferedQuestIds = def.OfferedQuestIds,
        Schedule = def.Schedule,
        Greeting = def.Greeting,
        IconGlyph = def.IconGlyph,
        ColorHex = def.ColorHex,
        CurrentDuty = NpcDutyKinds.Idle,
        TargetX = def.HomeX,
        TargetY = def.HomeY,
        TargetZ = def.HomeZ,
        TeachRecipeIds = def.TeachRecipeIds ?? Array.Empty<string>(),
        TeachTechniqueIds = def.TeachTechniqueIds ?? Array.Empty<string>(),
        TeachCyclingIds = def.TeachCyclingIds ?? Array.Empty<string>(),
        TeachClanId = def.TeachClanId,
        TeachSchoolId = def.TeachSchoolId,
        TeachFeeScales = def.TeachFeeScales
    };
}
