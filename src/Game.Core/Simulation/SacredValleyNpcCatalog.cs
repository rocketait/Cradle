using Game.Core.Models;
using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Book-flavored Sacred Valley settlements: townsfolk, crafter teachers, and Sacred Arts teachers
/// per clan/school zone. Schedules teach by day and Sleep at HomeX/Y at night.
/// Keep personal mastery out of wiki dumps — teachers share Path identity and recipe hints only.
/// </summary>
public static class SacredValleyNpcCatalog
{
    // Stable GUIDs per settlement NPC (a2xxxxxx range avoids starter valley a1xxxxxx).
    public static readonly Guid WeiCrafterId = Guid.Parse("a2000001-0000-4000-8000-000000000001");
    public static readonly Guid WeiTeacherId = Guid.Parse("a2000001-0000-4000-8000-000000000002");
    public static readonly Guid WeiVillagerId = Guid.Parse("a2000001-0000-4000-8000-000000000003");
    public static readonly Guid WeiGateWatchId = Guid.Parse("a2000001-0000-4000-8000-000000000004");
    public static readonly Guid WeiDyeApprenticeId = Guid.Parse("a2000001-0000-4000-8000-000000000005");
    public static readonly Guid WeiPlazaElderId = Guid.Parse("a2000001-0000-4000-8000-000000000006");

    public static readonly Guid LiCrafterId = Guid.Parse("a2000001-0000-4000-8000-000000000011");
    public static readonly Guid LiTeacherId = Guid.Parse("a2000001-0000-4000-8000-000000000012");
    public static readonly Guid LiVillagerId = Guid.Parse("a2000001-0000-4000-8000-000000000013");
    public static readonly Guid LiGateWatchId = Guid.Parse("a2000001-0000-4000-8000-000000000014");
    public static readonly Guid LiAuntId = Guid.Parse("a2000001-0000-4000-8000-000000000015");
    public static readonly Guid LiCousinId = Guid.Parse("a2000001-0000-4000-8000-000000000016");
    public static readonly Guid LiApprenticeId = Guid.Parse("a2000001-0000-4000-8000-000000000017");
    public static readonly Guid LiPrimerChestId = Guid.Parse("a3000001-0000-4000-8000-000000000012");

    public static readonly Guid KazanCrafterId = Guid.Parse("a2000001-0000-4000-8000-000000000021");
    public static readonly Guid KazanTeacherId = Guid.Parse("a2000001-0000-4000-8000-000000000022");
    public static readonly Guid KazanVillagerId = Guid.Parse("a2000001-0000-4000-8000-000000000023");
    public static readonly Guid KazanGateWatchId = Guid.Parse("a2000001-0000-4000-8000-000000000024");
    public static readonly Guid KazanAuntId = Guid.Parse("a2000001-0000-4000-8000-000000000025");
    public static readonly Guid KazanCousinId = Guid.Parse("a2000001-0000-4000-8000-000000000026");
    public static readonly Guid KazanApprenticeId = Guid.Parse("a2000001-0000-4000-8000-000000000027");
    public static readonly Guid KazanPrimerChestId = Guid.Parse("a3000001-0000-4000-8000-000000000013");

    public static readonly Guid GloryCrafterId = Guid.Parse("a2000001-0000-4000-8000-000000000031");
    public static readonly Guid GloryTeacherId = Guid.Parse("a2000001-0000-4000-8000-000000000032");

    public static readonly Guid SwordCrafterId = Guid.Parse("a2000001-0000-4000-8000-000000000041");
    public static readonly Guid SwordTeacherId = Guid.Parse("a2000001-0000-4000-8000-000000000042");

    public static readonly Guid LeafCrafterId = Guid.Parse("a2000001-0000-4000-8000-000000000051");
    public static readonly Guid LeafTeacherId = Guid.Parse("a2000001-0000-4000-8000-000000000052");

    public static readonly Guid WindCrafterId = Guid.Parse("a2000001-0000-4000-8000-000000000061");
    public static readonly Guid WindTeacherId = Guid.Parse("a2000001-0000-4000-8000-000000000062");

    public static readonly Guid FestivalHostId = Guid.Parse("a2000001-0000-4000-8000-000000000071");
    public static readonly Guid FestivalStewardId = Guid.Parse("a2000001-0000-4000-8000-000000000072");
    public static readonly Guid FestivalCrafterId = Guid.Parse("a2000001-0000-4000-8000-000000000073");
    /// <summary>Year-round festival duplicate of Aunt Whisper-Taught (same template for join/lesson quests).</summary>
    public static readonly Guid FestivalWeiTeacherId = Guid.Parse("a2000001-0000-4000-8000-000000000074");
    /// <summary>Year-round festival duplicate of Sewi the crafter.</summary>
    public static readonly Guid FestivalWeiCrafterId = Guid.Parse("a2000001-0000-4000-8000-000000000075");

    public static IReadOnlyList<NpcDefinition> BuildAll() =>
    [
        // --- Wei Clan (village ring around First Elder tower) ---
        Teacher(
            WeiCrafterId, "wei-crafter-sewi", "Sewi of the Fox Tailors", NpcRoles.CrafterTeacher,
            SacredValleyZoneCatalog.Ids.Wei, homeX: 9f, homeY: 0f, teachX: 7f, teachY: -2f,
            "#c4b5fd", "🧵",
            "Cloth and dye for festival veils. Bring patience — patterns aren't shouted in the street.",
            recipes: ["combine-fine-haft", "combine-herb-tonic"],
            techniques: null, cycling: null, clanId: null, schoolId: null),
        Teacher(
            WeiTeacherId, "wei-teacher-whisper", "Aunt Whisper-Taught", NpcRoles.SacredArtsTeacher,
            SacredValleyZoneCatalog.Ids.Wei, homeX: -9f, homeY: 0f, teachX: 3f, teachY: 2f,
            "#a855f7", "🦊",
            "The White Fox walks in light and dream. Finish Fox Favor before induction — Foxfire is a lesson, not a dropdown.",
            recipes: null,
            techniques: ["wei-foxfire-flash", "wei-whisper-veil", "wei-white-fox-mirage"],
            cycling: [CyclingTechniques.StillWater, CyclingTechniques.AspectImprint],
            clanId: AffiliationCatalog.Ids.Wei, schoolId: null,
            quests: ["wei-join-fox-favor", "wei-lesson-foxfire"]),
        Villager(
            WeiVillagerId, "wei-villager-kelsa", "Kelsa Wei",
            SacredValleyZoneCatalog.Ids.Wei, homeX: 0f, homeY: 9f, workX: 2f, workY: 3f,
            "#e9d5ff",
            "Family chest by the north cottage — bread and spirit water are free. Dip the bowl of madra before you chase Paths.",
            quests: QuestCatalog.FamilyStarterQuestIds(QuestCatalog.WeiMadraBowlId)),
        new NpcDefinition(
            Id: WeiGateWatchId,
            TemplateId: "wei-guard-renshu",
            Name: "Gate Watch Renshu",
            Role: NpcRoles.Guard,
            ZoneId: SacredValleyZoneCatalog.Ids.Wei,
            HomeX: -9f,
            HomeY: 9f,
            HomeZ: GroundZ(SacredValleyZoneCatalog.Ids.Wei, -9f, 9f),
            MaxHealth: 110f,
            IsHostile: false,
            CanTalk: true,
            OffersShop: false,
            ShopId: null,
            OfferedQuestIds: [],
            Schedule:
            [
                new NpcScheduleEntry(6f, 14f, NpcDutyKinds.GuardPost, 0f, 9f, GroundZ(SacredValleyZoneCatalog.Ids.Wei, 0f, 9f)),
                new NpcScheduleEntry(14f, 22f, NpcDutyKinds.Patrol, 7f, 7f, GroundZ(SacredValleyZoneCatalog.Ids.Wei, 7f, 7f)),
                new NpcScheduleEntry(22f, 6f, NpcDutyKinds.Sleep, -9f, 9f, GroundZ(SacredValleyZoneCatalog.Ids.Wei, -9f, 9f))
            ],
            Greeting: "Walk the ring path — tower at the heart, forest beyond. Break a cottage and the Fox hears.",
            IconGlyph: "🛡️",
            ColorHex: "#c4b5fd"),
        Villager(
            WeiDyeApprenticeId, "wei-villager-dye", "Lian the Dye-Pot",
            SacredValleyZoneCatalog.Ids.Wei, homeX: 9f, homeY: -9f, workX: 7f, workY: -2f,
            "#ddd6fe",
            "Purple for festival veils, white for the tower banners. Sewi keeps the patterns."),
        Villager(
            WeiPlazaElderId, "wei-villager-plaza", "Elder Auntie Fen",
            SacredValleyZoneCatalog.Ids.Wei, homeX: 0f, homeY: -9f, workX: 0f, workY: -5f,
            "#f5d0fe",
            "Offer at the fox shrine before you boast. Whisper-Taught listens for manners."),

        // --- Li Clan (S / Dragon River — walled town, south gate) ---
        Teacher(
            LiCrafterId, "li-crafter-venomkettle", "Venomkettle Fen", NpcRoles.CrafterTeacher,
            SacredValleyZoneCatalog.Ids.Li, homeX: -7f, homeY: -1f, teachX: 7f, teachY: -1.5f,
            "#4ade80", "🧪",
            "Serpent and tree. Compost and tonics — I'll show a recipe if you listen, not if you demand.",
            recipes: ["combine-rich-compost", "combine-herb-tonic"],
            techniques: null, cycling: null, clanId: null, schoolId: null),
        Teacher(
            LiTeacherId, "li-teacher-markuthline", "Cousin Markuth-Line", NpcRoles.SacredArtsTeacher,
            SacredValleyZoneCatalog.Ids.Li, homeX: -7f, homeY: 2f, teachX: 5.5f, teachY: -6f,
            "#16a34a", "🐍",
            "Li blood carries Venom. Dip Saet's bowl, walk your type Soft line, bring a Serpent Gift — then ask for a fang lesson.",
            recipes: null,
            techniques:
            [
                "li-serpents-fang", "li-toxic-coil", "li-venom-orb",
                "pure-empty-palm", "pure-soul-cloak", "pure-hollow-aegis"
            ],
            cycling: [CyclingTechniques.RavenousDraw, CyclingTechniques.RefiningFilter, CyclingTechniques.StillWater],
            clanId: AffiliationCatalog.Ids.Li, schoolId: null,
            quests: ["li-join-serpent-gift", "li-lesson-serpents-fang"]),
        Villager(
            LiVillagerId, "li-villager-saet", "Saet Li",
            SacredValleyZoneCatalog.Ids.Li, homeX: -2f, homeY: 4f, workX: 0f, workY: 1f,
            "#86efac",
            "Family chest inside the walls. Dip the bowl of madra — your type Soft line comes before Venom coils.",
            quests: QuestCatalog.FamilyStarterQuestIds(QuestCatalog.LiMadraBowlId)),
        new NpcDefinition(
            Id: LiGateWatchId,
            TemplateId: "li-guard-coil",
            Name: "Gate Watch Coil",
            Role: NpcRoles.Guard,
            ZoneId: SacredValleyZoneCatalog.Ids.Li,
            HomeX: 0f,
            HomeY: -8f,
            HomeZ: GroundZ(SacredValleyZoneCatalog.Ids.Li, 0f, -8f),
            MaxHealth: 115f,
            IsHostile: false,
            CanTalk: true,
            OffersShop: false,
            ShopId: null,
            OfferedQuestIds: [],
            Schedule:
            [
                new NpcScheduleEntry(6f, 14f, NpcDutyKinds.GuardPost, 0f, -10f, GroundZ(SacredValleyZoneCatalog.Ids.Li, 0f, -10f)),
                new NpcScheduleEntry(14f, 22f, NpcDutyKinds.Patrol, -5f, 0f, GroundZ(SacredValleyZoneCatalog.Ids.Li, -5f, 0f)),
                new NpcScheduleEntry(22f, 6f, NpcDutyKinds.Sleep, 0f, -8f, GroundZ(SacredValleyZoneCatalog.Ids.Li, 0f, -8f))
            ],
            Greeting: "South gate only — wall keeps the river fog and strangers honest. Pads under every door; don't climb the slope into a cottage.",
            IconGlyph: "🛡️",
            ColorHex: "#16a34a"),
        Villager(
            LiAuntId, "li-villager-vinekettle", "Aunt Vinekettle Ness",
            SacredValleyZoneCatalog.Ids.Li, homeX: -6f, homeY: 5f, workX: -2f, workY: 0f,
            "#4ade80",
            "Stew for kin, tea for guests. Saet keeps the bowl; I keep the vine pot."),
        Villager(
            LiCousinId, "li-villager-rens", "Cousin Rens the Herb-Picker",
            SacredValleyZoneCatalog.Ids.Li, homeX: 2f, homeY: 6f, workX: 6f, workY: 1f,
            "#86efac",
            "Pick herbs outside the wall — carefully. Bring me Plant Fiber if you want something for your hands.",
            quests: ["li-gather-fiber"]),
        Villager(
            LiApprenticeId, "li-villager-mei", "Apprentice Mei",
            SacredValleyZoneCatalog.Ids.Li, homeX: 6f, homeY: 3f, workX: -5f, workY: -1f,
            "#bbf7d0",
            "Fen says practice the posts before the kettle. Markuth says practice the bowl before the posts."),

        // --- Kazan Clan (W — flat terrace dugouts + undercroft gallery into Mount Venture) ---
        Teacher(
            KazanCrafterId, "kazan-crafter-orepit", "Orepit Jor", NpcRoles.CrafterTeacher,
            SacredValleyZoneCatalog.Ids.Kazan, homeX: -8f, homeY: -2f, teachX: -9.5f, teachY: -4f,
            "#b45309", "⛏️",
            "We sleep under the stone we work. Stairs at the adit drop you into the forge spur — patterns stay in the mountain unless I share them.",
            recipes: ["combine-hafted-spear", "combine-hafted-cleaver"],
            techniques: null, cycling: null, clanId: null, schoolId: null,
            homeZ: SacredValleyZoneCatalog.ResolveKazanMineZ(),
            teachZ: SacredValleyZoneCatalog.ResolveKazanMineZ()),
        Teacher(
            KazanTeacherId, "kazan-teacher-heartstone", "Heartstone Elder Brann", NpcRoles.SacredArtsTeacher,
            SacredValleyZoneCatalog.Ids.Kazan, homeX: -8f, homeY: 2f, teachX: -10.5f, teachY: 0f,
            "#92400e", "🪨",
            "Mountain's Heart is Earth through bone — flat dugouts above, Heartstone undercroft below. Dip Mira's bowl, walk your type, tithe ore, then the hammer lesson.",
            recipes: null,
            techniques:
            [
                "kazan-stone-hammer", "kazan-titans-shell", "kazan-obsidian-bulwark", "kazan-tectonic-quake",
                "pure-empty-palm", "pure-soul-cloak", "pure-hollow-aegis"
            ],
            cycling: [CyclingTechniques.PurificationWheel, CyclingTechniques.Wellspring, CyclingTechniques.StillWater],
            clanId: AffiliationCatalog.Ids.Kazan, schoolId: null,
            quests: ["kazan-join-ore-tithe", "kazan-lesson-stone-hammer"],
            homeZ: SacredValleyZoneCatalog.ResolveKazanMineZ(),
            teachZ: SacredValleyZoneCatalog.ResolveKazanMineZ()),
        Villager(
            KazanVillagerId, "kazan-villager-mira", "Mira Kazan",
            SacredValleyZoneCatalog.Ids.Kazan, homeX: -2f, homeY: 4f, workX: 0f, workY: 1f,
            "#fdba74",
            "Family dugout holds the chest and the bowl. Eat, dip madra, then follow your type before Brann's tithe down the adit stairs.",
            quests: QuestCatalog.FamilyStarterQuestIds(QuestCatalog.KazanMadraBowlId),
            homeZ: SacredValleyZoneCatalog.ResolveKazanPadZ(-2, 4),
            workZ: SacredValleyZoneCatalog.ResolveKazanPadZ(0, 1)),
        new NpcDefinition(
            Id: KazanGateWatchId,
            TemplateId: "kazan-guard-durn",
            Name: "Gate Watch Durn",
            Role: NpcRoles.Guard,
            ZoneId: SacredValleyZoneCatalog.Ids.Kazan,
            HomeX: 0f,
            HomeY: 8f,
            HomeZ: SacredValleyZoneCatalog.ResolveKazanPadZ(0, 8),
            MaxHealth: 115f,
            IsHostile: false,
            CanTalk: true,
            OffersShop: false,
            ShopId: null,
            OfferedQuestIds: [],
            Schedule:
            [
                new NpcScheduleEntry(6f, 14f, NpcDutyKinds.GuardPost, 0f, 8.5f, SacredValleyZoneCatalog.ResolveKazanPadZ(0, 8)),
                new NpcScheduleEntry(14f, 22f, NpcDutyKinds.Patrol, -3.5f, 0f, SacredValleyZoneCatalog.ResolveKazanPadZ(-3, 0)),
                new NpcScheduleEntry(22f, 6f, NpcDutyKinds.Sleep, 0f, 8f, SacredValleyZoneCatalog.ResolveKazanPadZ(0, 8))
            ],
            Greeting: "Flat terrace dugouts, adit stairs west into Venture undercroft, road north. Mind the mouth lintel — the deep halls sit under the rock.",
            IconGlyph: "🛡️",
            ColorHex: "#b45309"),
        Villager(
            KazanAuntId, "kazan-villager-ressa", "Aunt Stonekettle Ressa",
            SacredValleyZoneCatalog.Ids.Kazan, homeX: 5f, homeY: 6f, workX: -2f, workY: 0f,
            "#f59e0b",
            "Stew for miners in a rock kitchen on the flat pad. Mira keeps the bowl; I keep the pot warm against the stone.",
            homeZ: SacredValleyZoneCatalog.ResolveKazanPadZ(5, 6),
            workZ: SacredValleyZoneCatalog.ResolveKazanPadZ(-2, 0)),
        Villager(
            KazanCousinId, "kazan-villager-tam", "Cousin Tam the Ore-Sorter",
            SacredValleyZoneCatalog.Ids.Kazan, homeX: 2f, homeY: 5f, workX: 5f, workY: 0f,
            "#d97706",
            "Sort grit from heartstone at the yard. Bring me a stone chip if you want something to do with your hands.",
            quests: ["kazan-sort-ore"],
            homeZ: SacredValleyZoneCatalog.ResolveKazanPadZ(2, 5),
            workZ: SacredValleyZoneCatalog.ResolveKazanPadZ(5, 0)),
        Villager(
            KazanApprenticeId, "kazan-villager-pell", "Apprentice Pell",
            SacredValleyZoneCatalog.Ids.Kazan, homeX: 5f, homeY: 3f, workX: -1f, workY: -4f,
            "#fbbf24",
            "Bunk in the east bank dugout. Practice the south niches, then Orepit's forge undercroft — bowl first, always.",
            homeZ: SacredValleyZoneCatalog.ResolveKazanPadZ(5, 3),
            workZ: SacredValleyZoneCatalog.ResolveKazanPadZ(-1, -4)),

        // --- Heaven's Glory (Mt Samara) ---
        Teacher(
            GloryCrafterId, "glory-crafter-glassforge", "Glassforge Ren", NpcRoles.CrafterTeacher,
            SacredValleyZoneCatalog.Ids.HeavensGlory, homeX: -4f, homeY: 3f, teachX: 6f, teachY: -3f,
            "#fbbf24", "🪟",
            "Golden glass wants a hot forge and a quiet mouth. I'll tip one recipe — practice the rest.",
            recipes: ["combine-hafted-spear"],
            techniques: null, cycling: null, clanId: null, schoolId: null),
        Teacher(
            GloryTeacherId, "glory-teacher-samara", "Disciple Halen of Samara", NpcRoles.SacredArtsTeacher,
            SacredValleyZoneCatalog.Ids.HeavensGlory, homeX: -5f, homeY: 2f, teachX: 5f, teachY: -4f,
            "#f59e0b", "☀️",
            "Heaven's Glory is Light and Heat. Glass Offering first — beams burn the impatient.",
            recipes: null,
            techniques: ["heavens-glory-beam", "heavens-glory-solar-cloak", "heavens-glory-golden-glass"],
            cycling: [CyclingTechniques.AspectImprint, CyclingTechniques.RavenousDraw],
            clanId: null, schoolId: AffiliationCatalog.Ids.HeavensGlory,
            quests: ["glory-join-glass-offering"]),

        // --- Golden Sword (Mt Venture) ---
        Teacher(
            SwordCrafterId, "sword-crafter-goldsteel", "Goldsteel Smith Vek", NpcRoles.CrafterTeacher,
            SacredValleyZoneCatalog.Ids.GoldenSword, homeX: -4f, homeY: 3f, teachX: 6f, teachY: -3f,
            "#eab308", "⚔️",
            "Blades before boasting. One forge pattern from me; edge-sense you earn alone.",
            recipes: ["combine-hafted-cleaver", "combine-fine-haft"],
            techniques: null, cycling: null, clanId: null, schoolId: null),
        Teacher(
            SwordTeacherId, "sword-teacher-venture", "Blade Instructor Sairen", NpcRoles.SacredArtsTeacher,
            SacredValleyZoneCatalog.Ids.GoldenSword, homeX: -5f, homeY: 2f, teachX: 5f, teachY: -4f,
            "#fde68a", "🗡️",
            "Golden Sword means Sword Madra in the arm. Edge Tribute before enrollment — sparring teaches the rest.",
            recipes: null,
            techniques: ["golden-sword-rippling", "golden-sword-dancers-grip", "golden-sword-spirit-blade"],
            cycling: [CyclingTechniques.StillWater, CyclingTechniques.PurificationWheel],
            clanId: null, schoolId: AffiliationCatalog.Ids.GoldenSword,
            quests: ["sword-join-edge-tribute"]),

        // --- Fallen Leaf (Yoma) ---
        Teacher(
            LeafCrafterId, "leaf-crafter-grove", "Grove Brewer Ansa", NpcRoles.CrafterTeacher,
            SacredValleyZoneCatalog.Ids.FallenLeaf, homeX: -4f, homeY: 3f, teachX: 6f, teachY: -3f,
            "#22c55e", "🌿",
            "Spirit-fruit and tonic. Recipes hide in the leaves unless a grove-keeper shares them.",
            recipes: ["combine-herb-tonic", "combine-rich-compost"],
            techniques: null, cycling: null, clanId: null, schoolId: null),
        Teacher(
            LeafTeacherId, "leaf-teacher-yoma", "Leaf Adept Orun", NpcRoles.SacredArtsTeacher,
            SacredValleyZoneCatalog.Ids.FallenLeaf, homeX: -5f, homeY: 2f, teachX: 5f, teachY: -4f,
            "#15803d", "🍃",
            "Fallen Leaf is Life. Grove Gift first — I'll name the Path, not your limits.",
            recipes: null,
            techniques: ["fallen-leaf-vital-pulse", "fallen-leaf-verdant-surge", "fallen-leaf-blossom"],
            cycling: [CyclingTechniques.Wellspring, CyclingTechniques.RefiningFilter],
            clanId: null, schoolId: AffiliationCatalog.Ids.FallenLeaf,
            quests: ["leaf-join-grove-gift"]),

        // --- Holy Wind (Greatfather) ---
        Teacher(
            WindCrafterId, "wind-crafter-tears", "Tears Cordage Kin", NpcRoles.CrafterTeacher,
            SacredValleyZoneCatalog.Ids.HolyWind, homeX: -4f, homeY: 3f, teachX: 6f, teachY: -3f,
            "#38bdf8", "🪢",
            "Storm rope and haft work. I teach with my hands — ask once, then practice.",
            recipes: ["combine-fine-haft"],
            techniques: null, cycling: null, clanId: null, schoolId: null),
        Teacher(
            WindTeacherId, "wind-teacher-greatfather", "Storm Disciple Yara", NpcRoles.SacredArtsTeacher,
            SacredValleyZoneCatalog.Ids.HolyWind, homeX: -5f, homeY: 2f, teachX: 5f, teachY: -4f,
            "#7dd3fc", "💨",
            "Holy Wind is sudden weather: Wind, Light, Dream. Cordage Oath first — storms don't wiki well.",
            recipes: null,
            techniques: ["holy-wind-gale-cutter", "holy-wind-whisper-step", "holy-wind-tempest-domain"],
            cycling: [CyclingTechniques.RavenousDraw, CyclingTechniques.StillWater],
            clanId: null, schoolId: AffiliationCatalog.Ids.HolyWind,
            quests: ["wind-join-cordage-oath"]),

        // --- Seven-Year Festival (always open; Wei-hosted grounds, all clans welcome) ---
        Villager(
            FestivalHostId, "festival-host-orus", "Host Elder Orus-Wei",
            SacredValleyZoneCatalog.Ids.SevenYearFestival, homeX: -8f, homeY: 3f, workX: 0f, workY: -9f,
            "#e9d5ff",
            "The Orus arena stays open year-round — Wei hosts, every clan may gather. " +
            "Spiritual Origin tests are a different day."),
        Villager(
            FestivalStewardId, "festival-steward-ring", "Arena Steward Kelan",
            SacredValleyZoneCatalog.Ids.SevenYearFestival, homeX: -8f, homeY: 5f, workX: 0f, workY: 4f,
            "#c4b5fd",
            "Foundation brackets fight in the ring. Keep off the Orus boards unless you're called. Schools watch from the north box."),
        Teacher(
            FestivalCrafterId, "festival-crafter-veils", "Festival Veilwright Sera", NpcRoles.CrafterTeacher,
            SacredValleyZoneCatalog.Ids.SevenYearFestival, homeX: -5f, homeY: 4f, teachX: -3f, teachY: -10f,
            "#ddd6fe", "🎭",
            "Veils for every clan color. Bring Still Water margin-notes to unlock the cadence — or pay scales after.",
            recipes: ["combine-fine-haft"],
            techniques: null,
            cycling: [CyclingTechniques.StillWater],
            clanId: null, schoolId: null,
            quests: ["festival-book-still-water"],
            feeScales: 5),
        // Duplicates of Wei teachers so festival grounds stay useful year-round.
        Teacher(
            FestivalWeiTeacherId, "wei-teacher-whisper", "Aunt Whisper-Taught (Festival)", NpcRoles.SacredArtsTeacher,
            SacredValleyZoneCatalog.Ids.SevenYearFestival, homeX: -8f, homeY: 6f, teachX: 2f, teachY: -9f,
            "#a855f7", "🦊",
            "Even between seven-year cycles I keep a booth here. Fox Favor and Foxfire Sketch — same lessons as at home.",
            recipes: null,
            techniques: ["wei-foxfire-flash", "wei-whisper-veil", "wei-white-fox-mirage"],
            cycling: [CyclingTechniques.StillWater, CyclingTechniques.AspectImprint],
            clanId: AffiliationCatalog.Ids.Wei, schoolId: null,
            quests: ["wei-join-fox-favor", "wei-lesson-foxfire"]),
        Teacher(
            FestivalWeiCrafterId, "wei-crafter-sewi", "Sewi of the Fox Tailors (Festival)", NpcRoles.CrafterTeacher,
            SacredValleyZoneCatalog.Ids.SevenYearFestival, homeX: -7f, homeY: 5f, teachX: -2f, teachY: -10f,
            "#c4b5fd", "🧵",
            "Festival stall and home loft — same patterns either place.",
            recipes: ["combine-fine-haft", "combine-herb-tonic"],
            techniques: null, cycling: null, clanId: null, schoolId: null)
    ];

    /// <summary>
    /// Compact home cottages near settlement homes (west of spawn) for each faction zone.
    /// </summary>
    public static IReadOnlyList<WorldTile> BuildSettlementHomes(string zoneId)
    {
        var def = SacredValleyZoneCatalog.Get(zoneId);
        if (def is null ||
            (def.Kind != SacredValleyZoneKind.Clan && def.Kind != SacredValleyZoneKind.School))
        {
            return Array.Empty<WorldTile>();
        }

        var list = new List<WorldTile>();
        var now = DateTime.UtcNow;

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

        // Three small cottages west of spawn (matches teacher/villager Home coords ~ -5..-3, 2..4)
        void Cottage(int ox, int oy)
        {
            for (var x = ox; x <= ox + 2; x++)
            {
                for (var y = oy; y <= oy + 2; y++)
                {
                    var edge = x == ox || x == ox + 2 || y == oy || y == oy + 2;
                    var door = y == oy + 2 && x == ox + 1;
                    if (edge && !door)
                    {
                        Add(x, y, 0f, WorldTileTypes.WoodWall);
                    }
                    else
                    {
                        Add(x, y, 0f, WorldTileTypes.WoodFloor);
                    }
                }
            }
        }

        Cottage(-6, 2);
        Cottage(-3, 3);
        Cottage(-6, 5);
        return list;
    }

    /// <summary>
    /// Staff cottages west of the Seven-Year Festival Orus arena (night Sleep homes).
    /// </summary>
    public static IReadOnlyList<WorldTile> BuildFestivalHomes(string zoneId)
    {
        if (!string.Equals(zoneId, SacredValleyZoneCatalog.Ids.SevenYearFestival, StringComparison.OrdinalIgnoreCase))
        {
            return Array.Empty<WorldTile>();
        }

        var list = new List<WorldTile>();
        var now = DateTime.UtcNow;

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

        void Cottage(int ox, int oy)
        {
            for (var x = ox; x <= ox + 2; x++)
            {
                for (var y = oy; y <= oy + 2; y++)
                {
                    var edge = x == ox || x == ox + 2 || y == oy || y == oy + 2;
                    var door = y == oy && x == ox + 1;
                    if (edge && !door)
                    {
                        Add(x, y, 0f, WorldTileTypes.WoodWall);
                    }
                    else
                    {
                        Add(x, y, 0f, WorldTileTypes.WoodFloor);
                    }
                }
            }
        }

        Cottage(-10, 2);
        Cottage(-10, 5);
        Cottage(-7, 3);
        return list;
    }

    private static float GroundZ(string zoneId, float x, float y) =>
        MathF.Round(TerrainHeightmap.EvaluateBaseZ(zoneId, x, y), 3);

    /// <summary>
    /// Free hospitality food/water chests in Wei / Li / Kazan family cottages (sister/kin).
    /// Stable GUIDs so live DBs seed once without duplicating or touching the Wei tile redesign.
    /// </summary>
    public static readonly Guid WeiHospitalityChestId = Guid.Parse("a3000001-0000-4000-8000-000000000001");
    public static readonly Guid LiHospitalityChestId = Guid.Parse("a3000001-0000-4000-8000-000000000002");
    public static readonly Guid KazanHospitalityChestId = Guid.Parse("a3000001-0000-4000-8000-000000000003");

    public static IReadOnlyList<InventoryContainer> BuildHospitalityChests()
    {
        var now = DateTime.UtcNow;
        var def = ContainerTypes.GetDefaults(ContainerTypes.WorldChest);

        InventoryContainer Chest(Guid id, string zoneId, string name, float x, float y, float z)
        {
            var chest = new InventoryContainer
            {
                Id = id,
                OwnerCharacterId = null,
                ContainerType = ContainerTypes.WorldChest,
                Name = name,
                MaxSlots = def.MaxSlots,
                MaxWeight = def.MaxWeight,
                MaxItemBulk = def.MaxItemBulk,
                IsStealable = true,
                IsPrivate = false,
                IsEquipped = false,
                IsFollowing = false,
                ZoneId = zoneId,
                X = x,
                Y = y,
                Z = z,
                UpdatedAt = now
            };
            // Hospitality only — not a craft-station bypass. Mundane cooking still needs pots/benches.
            chest.Items.AddRange(
            [
                new InventoryItem
                {
                    Id = Guid.NewGuid(), ContainerId = id, ItemDefinitionId = ResourceDropRules.TrailBreadId,
                    Quantity = 6, SlotIndex = 0, UpdatedAt = now
                },
                new InventoryItem
                {
                    Id = Guid.NewGuid(), ContainerId = id, ItemDefinitionId = ResourceDropRules.SimpleStewId,
                    Quantity = 3, SlotIndex = 1, UpdatedAt = now
                },
                new InventoryItem
                {
                    Id = Guid.NewGuid(), ContainerId = id, ItemDefinitionId = "orus-fruit",
                    Quantity = 4, SlotIndex = 2, UpdatedAt = now
                },
                new InventoryItem
                {
                    Id = Guid.NewGuid(), ContainerId = id, ItemDefinitionId = "spirit-water-flask",
                    Quantity = 6, SlotIndex = 3, UpdatedAt = now
                },
                new InventoryItem
                {
                    Id = Guid.NewGuid(), ContainerId = id, ItemDefinitionId = ResourceDropRules.HerbalTeaId,
                    Quantity = 4, SlotIndex = 4, UpdatedAt = now
                }
            ]);
            return chest;
        }

        // Wei north cottage interior (Kelsa home ~0,9). Li middle cottage (~-2,4).
        // Kazan Mira cottage interior (~-2,4) — pad-flattened village keeps this cell indoors.
        return
        [
            Chest(
                WeiHospitalityChestId,
                SacredValleyZoneCatalog.Ids.Wei,
                "Wei Family Hospitality Chest",
                x: 0f, y: 9f, z: GroundZ(SacredValleyZoneCatalog.Ids.Wei, 0f, 9f)),
            Chest(
                LiHospitalityChestId,
                SacredValleyZoneCatalog.Ids.Li,
                "Li Family Hospitality Chest",
                x: -2f, y: 4f, z: SacredValleyZoneCatalog.ResolveLiPadZ(-2, 4)),
            Chest(
                KazanHospitalityChestId,
                SacredValleyZoneCatalog.Ids.Kazan,
                "Kazan Family Hospitality Chest",
                x: -2f, y: 4f, z: SacredValleyZoneCatalog.ResolveKazanPadZ(-2, 4))
        ];
    }

    /// <summary>
    /// Small stash with Mountain's Heart Primer near Mira's hearth (idempotent by stable container id).
    /// </summary>
    public static IReadOnlyList<InventoryContainer> BuildKazanPrimerStash()
    {
        var now = DateTime.UtcNow;
        var def = ContainerTypes.GetDefaults(ContainerTypes.WorldChest);
        var id = KazanPrimerChestId;
        var chest = new InventoryContainer
        {
            Id = id,
            OwnerCharacterId = null,
            ContainerType = ContainerTypes.WorldChest,
            Name = "Kazan Path Notes Stash",
            MaxSlots = def.MaxSlots,
            MaxWeight = def.MaxWeight,
            MaxItemBulk = def.MaxItemBulk,
            IsStealable = true,
            IsPrivate = false,
            IsEquipped = false,
            IsFollowing = false,
            ZoneId = SacredValleyZoneCatalog.Ids.Kazan,
            X = -1.5f,
            Y = 4.2f,
            Z = SacredValleyZoneCatalog.ResolveKazanPadZ(-2, 4),
            UpdatedAt = now
        };
        chest.Items.Add(new InventoryItem
        {
            Id = Guid.NewGuid(),
            ContainerId = id,
            ItemDefinitionId = "mountain-heart-primer",
            Quantity = 1,
            SlotIndex = 0,
            UpdatedAt = now
        });
        return [chest];
    }

    /// <summary>
    /// Small stash with Serpent Tree Primer near Saet's hearth (idempotent by stable container id).
    /// </summary>
    public static IReadOnlyList<InventoryContainer> BuildLiPrimerStash()
    {
        var now = DateTime.UtcNow;
        var def = ContainerTypes.GetDefaults(ContainerTypes.WorldChest);
        var id = LiPrimerChestId;
        var chest = new InventoryContainer
        {
            Id = id,
            OwnerCharacterId = null,
            ContainerType = ContainerTypes.WorldChest,
            Name = "Li Path Notes Stash",
            MaxSlots = def.MaxSlots,
            MaxWeight = def.MaxWeight,
            MaxItemBulk = def.MaxItemBulk,
            IsStealable = true,
            IsPrivate = false,
            IsEquipped = false,
            IsFollowing = false,
            ZoneId = SacredValleyZoneCatalog.Ids.Li,
            X = -1.5f,
            Y = 4.2f,
            Z = SacredValleyZoneCatalog.ResolveLiPadZ(-2, 4),
            UpdatedAt = now
        };
        chest.Items.Add(new InventoryItem
        {
            Id = Guid.NewGuid(),
            ContainerId = id,
            ItemDefinitionId = "serpent-tree-primer",
            Quantity = 1,
            SlotIndex = 0,
            UpdatedAt = now
        });
        return [chest];
    }

    private static NpcDefinition Villager(
        Guid id,
        string templateId,
        string name,
        string zoneId,
        float homeX,
        float homeY,
        float workX,
        float workY,
        string color,
        string greeting,
        IReadOnlyList<string>? quests = null,
        float? homeZ = null,
        float? workZ = null)
    {
        var resolvedHomeZ = homeZ ?? GroundZ(zoneId, homeX, homeY);
        var resolvedWorkZ = workZ ?? GroundZ(zoneId, workX, workY);
        return new(
            Id: id,
            TemplateId: templateId,
            Name: name,
            Role: NpcRoles.Villager,
            ZoneId: zoneId,
            HomeX: homeX,
            HomeY: homeY,
            HomeZ: resolvedHomeZ,
            MaxHealth: 70f,
            IsHostile: false,
            CanTalk: true,
            OffersShop: false,
            ShopId: null,
            OfferedQuestIds: quests ?? Array.Empty<string>(),
            Schedule:
            [
                new NpcScheduleEntry(7f, 20f, NpcDutyKinds.Idle, workX, workY, resolvedWorkZ),
                new NpcScheduleEntry(20f, 7f, NpcDutyKinds.Sleep, homeX, homeY, resolvedHomeZ)
            ],
            Greeting: greeting,
            IconGlyph: "👤",
            ColorHex: color);
    }

    private static NpcDefinition Teacher(
        Guid id,
        string templateId,
        string name,
        string role,
        string zoneId,
        float homeX,
        float homeY,
        float teachX,
        float teachY,
        string color,
        string glyph,
        string greeting,
        IReadOnlyList<string>? recipes,
        IReadOnlyList<string>? techniques,
        IReadOnlyList<string>? cycling,
        string? clanId,
        string? schoolId,
        IReadOnlyList<string>? quests = null,
        int feeScales = 0,
        float? homeZ = null,
        float? teachZ = null)
    {
        var resolvedHomeZ = homeZ ?? GroundZ(zoneId, homeX, homeY);
        var resolvedTeachZ = teachZ ?? GroundZ(zoneId, teachX, teachY);
        return new(
            Id: id,
            TemplateId: templateId,
            Name: name,
            Role: role,
            ZoneId: zoneId,
            HomeX: homeX,
            HomeY: homeY,
            HomeZ: resolvedHomeZ,
            MaxHealth: 90f,
            IsHostile: false,
            CanTalk: true,
            OffersShop: false,
            ShopId: null,
            OfferedQuestIds: quests ?? Array.Empty<string>(),
            Schedule:
            [
                new NpcScheduleEntry(7f, 19f, NpcDutyKinds.Teach, teachX, teachY, resolvedTeachZ),
                new NpcScheduleEntry(19f, 7f, NpcDutyKinds.Sleep, homeX, homeY, resolvedHomeZ)
            ],
            Greeting: greeting,
            IconGlyph: glyph,
            ColorHex: color,
            TeachRecipeIds: recipes,
            TeachTechniqueIds: techniques,
            TeachCyclingIds: cycling,
            TeachClanId: clanId,
            TeachSchoolId: schoolId,
            TeachFeeScales: feeScales);
    }
}
