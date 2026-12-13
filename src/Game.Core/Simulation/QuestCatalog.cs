using System.Text.Json;
using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Valley quest definitions. Invisible quests are anti-wiki: omitted from UI until discovered or completed.
/// </summary>
public static class QuestCatalog
{
    public const string CellarRatsId = "cellar-rats";
    public const string MarketFiberId = "market-fiber";
    public const string QuietKindlingId = "quiet-kindling";

    // Path-network traveler quests (SacredValleyPathNetworkCatalog).
    public const string PathTrailBreadId = "path-trail-bread";
    public const string PathFestivalFruitId = "path-festival-fruit";
    public const string PathRiverFiberId = "path-river-fiber";
    public const string PathOreParcelId = "path-ore-parcel";
    public const string PathBorderSalveId = "path-border-salve";

    public const string WeiMadraBowlId = "wei-madra-bowl";
    public const string LiMadraBowlId = "li-madra-bowl";
    public const string KazanMadraBowlId = "kazan-madra-bowl";

    public const string PathStrikerId = "path-striker-line";
    public const string PathEnforcerId = "path-enforcer-line";
    public const string PathForgerId = "path-forger-line";
    public const string PathRulerId = "path-ruler-line";
    public const string PathUnsouledId = "path-unsouled-line";

    public static readonly string[] AllMadraBowlIds =
    [
        WeiMadraBowlId,
        LiMadraBowlId,
        KazanMadraBowlId
    ];

    public static readonly string[] AllPathLineIds =
    [
        PathStrikerId,
        PathEnforcerId,
        PathForgerId,
        PathRulerId,
        PathUnsouledId
    ];

    /// <summary>Bowl + type-line quests offered by each starter-town family villager.</summary>
    public static IReadOnlyList<string> FamilyStarterQuestIds(string bowlQuestId) =>
    [
        bowlQuestId,
        PathStrikerId,
        PathEnforcerId,
        PathForgerId,
        PathRulerId,
        PathUnsouledId
    ];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    private static readonly QuestDefinition[] All =
    [
        new QuestDefinition(
            Id: CellarRatsId,
            Title: "Cellar Rats",
            Description: "Guard Shen wants the Sacred Pavilion cellar cleared of Valley Rats.",
            Kind: QuestKinds.Kill,
            GiverNpcTemplateId: NpcCatalog.GuardShenTemplate,
            TargetTemplateId: NpcCatalog.ValleyRatTemplate,
            DeliverItemDefinitionId: null,
            RequiredCount: 3,
            RewardItemDefinitionId: "orus-fruit",
            RewardQuantity: 2,
            RewardScales: 5,
            IsInvisible: false,
            CompletionMessage: "The cellar is quiet again. Shen nods once."),

        new QuestDefinition(
            Id: MarketFiberId,
            Title: "Market Fiber",
            Description: "Merchant Wei needs Plant Fiber for the stall shelves.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: NpcCatalog.MerchantWeiTemplate,
            TargetTemplateId: null,
            DeliverItemDefinitionId: ResourceDropRules.PlantFiberId,
            RequiredCount: 5,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 8,
            IsInvisible: false,
            CompletionMessage: "Wei weighs the fiber and slides Lowgrade Scales across the counter."),

        new QuestDefinition(
            Id: QuietKindlingId,
            Title: "Quiet Kindling",
            Description: "Someone needed Cut Wood for winter kindling — without posting a notice.",
            Kind: QuestKinds.Invisible,
            GiverNpcTemplateId: NpcCatalog.ElderMiraTemplate,
            TargetTemplateId: null,
            DeliverItemDefinitionId: ResourceDropRules.CutWoodId,
            RequiredCount: 5,
            RewardItemDefinitionId: "healing-salve",
            RewardQuantity: 1,
            RewardScales: 3,
            IsInvisible: true,
            CompletionMessage: "Elder Mira warms her hands on the wood. \"You noticed without being asked. That matters.\""),

        // --- Bowl of madra spirit test (all staying starter towns) ---
        new QuestDefinition(
            Id: WeiMadraBowlId,
            Title: "Bowl of Madra",
            Description:
                "Kelsa Wei keeps a clay bowl of madra by the family chest. Dip your hands — the bowl reveals " +
                "Striker, Enforcer, Forger, Ruler, or Unsouled. Eat free bread and water from the chest first if you need them.",
            Kind: QuestKinds.Reveal,
            GiverNpcTemplateId: "wei-villager-kelsa",
            TargetTemplateId: null,
            DeliverItemDefinitionId: null,
            RequiredCount: 1,
            RewardItemDefinitionId: ResourceDropRules.TrailBreadId,
            RewardQuantity: 1,
            RewardScales: 3,
            IsInvisible: false,
            CompletionMessage: "The bowl answers. Follow the path line that matches what rose from the madra.",
            RewardReputationFactionId: AffiliationCatalog.Ids.Wei,
            RewardReputationAmount: 4,
            RewardCyclingIds: [CyclingTechniques.StillWater],
            RewardUnlockTeachId: CyclingTechniques.StillWater),

        new QuestDefinition(
            Id: LiMadraBowlId,
            Title: "Bowl of Madra",
            Description:
                "Saet Li keeps a serpent-marked bowl of madra at home. Dip your hands to learn your first Sacred Arts type. " +
                "Family hospitality chest holds stew and water.",
            Kind: QuestKinds.Reveal,
            GiverNpcTemplateId: "li-villager-saet",
            TargetTemplateId: null,
            DeliverItemDefinitionId: null,
            RequiredCount: 1,
            RewardItemDefinitionId: ResourceDropRules.SimpleStewId,
            RewardQuantity: 1,
            RewardScales: 3,
            IsInvisible: false,
            CompletionMessage: "The bowl answers. Follow the path line that matches what rose from the madra.",
            RewardReputationFactionId: AffiliationCatalog.Ids.Li,
            RewardReputationAmount: 4,
            RewardCyclingIds: [CyclingTechniques.RavenousDraw],
            RewardUnlockTeachId: CyclingTechniques.RavenousDraw),

        new QuestDefinition(
            Id: KazanMadraBowlId,
            Title: "Bowl of Madra",
            Description:
                "Mira Kazan keeps a stone bowl of madra by the cottage hearth. Dip your hands — path type first, ore tithe later. " +
                "Bread and flasks wait in the family chest.",
            Kind: QuestKinds.Reveal,
            GiverNpcTemplateId: "kazan-villager-mira",
            TargetTemplateId: null,
            DeliverItemDefinitionId: null,
            RequiredCount: 1,
            RewardItemDefinitionId: ResourceDropRules.TrailBreadId,
            RewardQuantity: 1,
            RewardScales: 3,
            IsInvisible: false,
            CompletionMessage: "The bowl answers. Follow the path line that matches what rose from the madra.",
            RewardReputationFactionId: AffiliationCatalog.Ids.Kazan,
            RewardReputationAmount: 4,
            RewardCyclingIds: [CyclingTechniques.Wellspring],
            RewardUnlockTeachId: CyclingTechniques.Wellspring),

        // --- Type-based early lines (after any town bowl; soft-gated by madra-bowl reveal) ---
        new QuestDefinition(
            Id: PathStrikerId,
            Title: "Striker Line",
            Description:
                "The bowl named you Striker. Bring Orus Fruit from the family chest — then seek your clan teacher for the Path join.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: null,
            TargetTemplateId: null,
            DeliverItemDefinitionId: "orus-fruit",
            RequiredCount: 1,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 2,
            IsInvisible: false,
            CompletionMessage:
                "\"Striker hands. Practice Empty Palm on the Paper Doll, then take Fox Favor / Serpent Gift / Ore Tithe with your clan teacher.\"",
            RewardTechniqueIds: ["pure-empty-palm"],
            RewardUnlockTeachId: "pure-empty-palm",
            RequiresAnyCompletedQuestIds: AllMadraBowlIds,
            RequiresPathType: TechniqueTypes.Striker),

        new QuestDefinition(
            Id: PathEnforcerId,
            Title: "Enforcer Line",
            Description:
                "The bowl named you Enforcer. Bring Plant Fiber for practice wraps — then your clan teacher's join quest.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: null,
            TargetTemplateId: null,
            DeliverItemDefinitionId: ResourceDropRules.PlantFiberId,
            RequiredCount: 2,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 2,
            IsInvisible: false,
            CompletionMessage:
                "\"Enforcer blood. Loop Soul Cloak on the Paper Doll, then the clan join when ready.\"",
            RewardTechniqueIds: ["pure-soul-cloak"],
            RewardUnlockTeachId: "pure-soul-cloak",
            RequiresAnyCompletedQuestIds: AllMadraBowlIds,
            RequiresPathType: TechniqueTypes.Enforcer),

        new QuestDefinition(
            Id: PathForgerId,
            Title: "Forger Line",
            Description:
                "The bowl named you Forger. Bring Cut Wood blanks for construct practice — then the clan join.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: null,
            TargetTemplateId: null,
            DeliverItemDefinitionId: ResourceDropRules.CutWoodId,
            RequiredCount: 2,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 2,
            IsInvisible: false,
            CompletionMessage:
                "\"Forger hands. Shape Hollow Aegis off the body, then ask your clan teacher for induction.\"",
            RewardTechniqueIds: ["pure-hollow-aegis"],
            RewardUnlockTeachId: "pure-hollow-aegis",
            RequiresAnyCompletedQuestIds: AllMadraBowlIds,
            RequiresPathType: TechniqueTypes.Forger),

        new QuestDefinition(
            Id: PathRulerId,
            Title: "Ruler Line",
            Description:
                "The bowl named you Ruler. Bring Spirit Water — then seek ambient Vital Aura and your clan teacher's join.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: null,
            TargetTemplateId: null,
            DeliverItemDefinitionId: "spirit-water-flask",
            RequiredCount: 1,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 2,
            IsInvisible: false,
            CompletionMessage:
                "\"Ruler breath. Empty Palm until you find matching Vital Aura — then the clan join. Domains come later.\"",
            RewardTechniqueIds: ["pure-empty-palm"],
            RewardUnlockTeachId: "pure-empty-palm",
            RewardCyclingIds: [CyclingTechniques.StillWater],
            RequiresAnyCompletedQuestIds: AllMadraBowlIds,
            RequiresPathType: TechniqueTypes.Ruler),

        new QuestDefinition(
            Id: PathUnsouledId,
            Title: "Unsouled Line",
            Description:
                "The bowl stayed still — Unsouled. Bring Orus Fruit quietly. Pure Empty Palm is still a Path; clan teachers still listen.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: null,
            TargetTemplateId: null,
            DeliverItemDefinitionId: "orus-fruit",
            RequiredCount: 1,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 2,
            IsInvisible: false,
            CompletionMessage:
                "\"Unsouled is not empty forever. Empty Palm, Still Water, and the clan join when you choose to climb.\"",
            RewardTechniqueIds: ["pure-empty-palm"],
            RewardUnlockTeachId: "pure-empty-palm",
            RewardCyclingIds: [CyclingTechniques.StillWater],
            RequiresAnyCompletedQuestIds: AllMadraBowlIds,
            RequiresPathType: MadraBowlReveal.Unsouled),

        // --- Sacred Valley faction join + teach lessons (after type path line) ---
        new QuestDefinition(
            Id: "wei-join-fox-favor",
            Title: "Fox Favor",
            Description: "Bring Orus Fruit to Aunt Whisper-Taught. Prove you listen before she names the White Fox Path.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: "wei-teacher-whisper",
            TargetTemplateId: null,
            DeliverItemDefinitionId: "orus-fruit",
            RequiredCount: 2,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 4,
            IsInvisible: false,
            CompletionMessage: "Whisper-Taught nods. \"The Path is open — induction when you ask. Foxfire waits on another lesson.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.Wei,
            RewardReputationAmount: 20,
            UnlocksFactionJoinId: AffiliationCatalog.Ids.Wei,
            RequiresAnyCompletedQuestIds: AllPathLineIds),

        new QuestDefinition(
            Id: "wei-lesson-foxfire",
            Title: "Foxfire Sketch",
            Description: "Return a White Fox Primer so Whisper-Taught can walk you through Foxfire Flash — feel before form.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: "wei-teacher-whisper",
            TargetTemplateId: null,
            DeliverItemDefinitionId: "white-fox-primer",
            RequiredCount: 1,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 2,
            IsInvisible: false,
            CompletionMessage: "She traces Light down your arm. \"Blind, then strike. Your PersonalPath still decides the true line.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.Wei,
            RewardReputationAmount: 8,
            RewardTechniqueIds: ["wei-foxfire-flash"],
            RewardUnlockTeachId: "wei-foxfire-flash"),

        new QuestDefinition(
            Id: "li-join-serpent-gift",
            Title: "Serpent Gift",
            Description: "Deliver Herb Tonic materials' cousin — Herb Tonic itself — to Cousin Markuth-Line.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: "li-teacher-markuthline",
            TargetTemplateId: null,
            DeliverItemDefinitionId: ResourceDropRules.HerbTonicId,
            RequiredCount: 1,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 4,
            IsInvisible: false,
            CompletionMessage: "Markuth-Line tastes the tonic. \"Li blood listens. Ask for induction when ready.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.Li,
            RewardReputationAmount: 20,
            UnlocksFactionJoinId: AffiliationCatalog.Ids.Li,
            RequiresAnyCompletedQuestIds: AllPathLineIds),

        new QuestDefinition(
            Id: "li-lesson-serpents-fang",
            Title: "Serpent's Fang Sketch",
            Description:
                "Return a Serpent Tree Primer so Markuth-Line can walk you through Serpent's Fang — feel before form. " +
                "Finish Serpent Gift first.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: "li-teacher-markuthline",
            TargetTemplateId: null,
            DeliverItemDefinitionId: "serpent-tree-primer",
            RequiredCount: 1,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 2,
            IsInvisible: false,
            CompletionMessage:
                "Markuth sets your stance over the coil posts. \"Drive Venom through the fang — your PersonalPath still decides the true line.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.Li,
            RewardReputationAmount: 8,
            RewardTechniqueIds: ["li-serpents-fang"],
            RewardUnlockTeachId: "li-serpents-fang",
            RequiresCompletedQuestId: "li-join-serpent-gift"),

        new QuestDefinition(
            Id: "li-gather-fiber",
            Title: "Pick the Vine",
            Description: "Cousin Rens wants Plant Fiber from outside the wall — bring two bundles for the vine bins.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: "li-villager-rens",
            TargetTemplateId: null,
            DeliverItemDefinitionId: ResourceDropRules.PlantFiberId,
            RequiredCount: 2,
            RewardItemDefinitionId: ResourceDropRules.SimpleStewId,
            RewardQuantity: 1,
            RewardScales: 2,
            IsInvisible: false,
            CompletionMessage: "Rens bins the fiber. \"Hands before Path. Saet's bowl still comes first for Soft lines.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.Li,
            RewardReputationAmount: 3),

        new QuestDefinition(
            Id: "kazan-join-ore-tithe",
            Title: "Ore Tithe",
            Description: "Bring Rough Stone to Heartstone Elder Brann as a miner's tithe.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: "kazan-teacher-heartstone",
            TargetTemplateId: null,
            DeliverItemDefinitionId: ResourceDropRules.RoughStoneId,
            RequiredCount: 6,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 5,
            IsInvisible: false,
            CompletionMessage: "Brann stacks the stone. \"Mountain's Heart remembers tithes. Induction is yours to ask. Hammer lesson when you bring the primer.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.Kazan,
            RewardReputationAmount: 20,
            UnlocksFactionJoinId: AffiliationCatalog.Ids.Kazan,
            RequiresAnyCompletedQuestIds: AllPathLineIds),

        new QuestDefinition(
            Id: "kazan-lesson-stone-hammer",
            Title: "Heartstone Hammer Sketch",
            Description:
                "Return a Mountain's Heart Primer so Brann can walk you through Mountain's Hammer — feel Earth in the strike before form.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: "kazan-teacher-heartstone",
            TargetTemplateId: null,
            DeliverItemDefinitionId: "mountain-heart-primer",
            RequiredCount: 1,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 2,
            IsInvisible: false,
            CompletionMessage:
                "Brann sets your stance over stone. \"Drive Earth Madra through the hammer — your PersonalPath still decides the true line.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.Kazan,
            RewardReputationAmount: 8,
            RewardTechniqueIds: ["kazan-stone-hammer"],
            RewardUnlockTeachId: "kazan-stone-hammer",
            RequiresCompletedQuestId: "kazan-join-ore-tithe"),

        new QuestDefinition(
            Id: "kazan-sort-ore",
            Title: "Sort the Grit",
            Description: "Cousin Tam wants Rough Stone chips sorted at the plaza — bring three for the ore bins.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: "kazan-villager-tam",
            TargetTemplateId: null,
            DeliverItemDefinitionId: ResourceDropRules.RoughStoneId,
            RequiredCount: 3,
            RewardItemDefinitionId: ResourceDropRules.TrailBreadId,
            RewardQuantity: 1,
            RewardScales: 2,
            IsInvisible: false,
            CompletionMessage: "Tam bins the chips. \"Hands before Path. Mira's bowl still comes first for Soft lines.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.Kazan,
            RewardReputationAmount: 3),

        new QuestDefinition(
            Id: "glory-join-glass-offering",
            Title: "Glass Offering",
            Description: "Offer Spirit Water to Disciple Halen of Samara under the halo.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: "glory-teacher-samara",
            TargetTemplateId: null,
            DeliverItemDefinitionId: "spirit-water-flask",
            RequiredCount: 1,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 4,
            IsInvisible: false,
            CompletionMessage: "Halen tips the flask toward Samara's light. \"Heaven's Glory will take you — ask when ready.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.HeavensGlory,
            RewardReputationAmount: 20,
            UnlocksFactionJoinId: AffiliationCatalog.Ids.HeavensGlory),

        new QuestDefinition(
            Id: "sword-join-edge-tribute",
            Title: "Edge Tribute",
            Description: "Bring Cut Wood haft blanks to Blade Instructor Sairen.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: "sword-teacher-venture",
            TargetTemplateId: null,
            DeliverItemDefinitionId: ResourceDropRules.CutWoodId,
            RequiredCount: 4,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 4,
            IsInvisible: false,
            CompletionMessage: "Sairen weighs the wood. \"Goldsteel needs honest hafts. Ask for Golden Sword enrollment.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.GoldenSword,
            RewardReputationAmount: 20,
            UnlocksFactionJoinId: AffiliationCatalog.Ids.GoldenSword),

        new QuestDefinition(
            Id: "leaf-join-grove-gift",
            Title: "Grove Gift",
            Description: "Bring Orus Fruit to Leaf Adept Orun as a grove offering.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: "leaf-teacher-yoma",
            TargetTemplateId: null,
            DeliverItemDefinitionId: "orus-fruit",
            RequiredCount: 3,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 4,
            IsInvisible: false,
            CompletionMessage: "Orun plants a seed beside the fruit. \"Fallen Leaf opens — ask when your roots are ready.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.FallenLeaf,
            RewardReputationAmount: 20,
            UnlocksFactionJoinId: AffiliationCatalog.Ids.FallenLeaf),

        new QuestDefinition(
            Id: "wind-join-cordage-oath",
            Title: "Cordage Oath",
            Description: "Deliver Plant Fiber to Storm Disciple Yara for storm cord.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: "wind-teacher-greatfather",
            TargetTemplateId: null,
            DeliverItemDefinitionId: ResourceDropRules.PlantFiberId,
            RequiredCount: 6,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 4,
            IsInvisible: false,
            CompletionMessage: "Yara knots the fiber into a storm hitch. \"Holy Wind will take you — ask for induction.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.HolyWind,
            RewardReputationAmount: 20,
            UnlocksFactionJoinId: AffiliationCatalog.Ids.HolyWind),

        new QuestDefinition(
            Id: "festival-book-still-water",
            Title: "Still Water Margin",
            Description: "Bring a Still Water margin-note book to the Festival Veilwright — she sells the cadence for a fee afterward, or unlocks study now.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: "festival-crafter-veils",
            TargetTemplateId: null,
            DeliverItemDefinitionId: "still-water-margin",
            RequiredCount: 1,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 1,
            IsInvisible: false,
            CompletionMessage: "Sera tucks the margin notes away. \"Still Water is unlocked — pay a few scales if you want the feel from me.\"",
            RewardUnlockTeachId: CyclingTechniques.StillWater,
            RewardCyclingIds: null),

        new QuestDefinition(
            Id: PathTrailBreadId,
            Title: "Trail Bread Run",
            Description: "Courier Hesh on the Valley Floor needs Trail Bread for the next leg to Li.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: SacredValleyPathNetworkCatalog.FloorCourierTemplate,
            TargetTemplateId: null,
            DeliverItemDefinitionId: "trail-bread",
            RequiredCount: 2,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 6,
            IsInvisible: false,
            CompletionMessage: "Hesh tucks the loaves into his satchel. \"Wei north, Li south — follow the signs.\""),

        new QuestDefinition(
            Id: PathFestivalFruitId,
            Title: "Festival Orus",
            Description: "Peddler Nira on the Wei road wants Orus Fruit for Festival stall samples.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: SacredValleyPathNetworkCatalog.WeiRoadPeddlerTemplate,
            TargetTemplateId: null,
            DeliverItemDefinitionId: "orus-fruit",
            RequiredCount: 2,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 5,
            IsInvisible: false,
            CompletionMessage: "Nira grins. \"Take the north road to the Festival grounds — the signs won't lie.\""),

        new QuestDefinition(
            Id: PathRiverFiberId,
            Title: "River Road Fiber",
            Description: "Runner Solla outside Li's south gate needs Plant Fiber for wet-road bindings.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: SacredValleyPathNetworkCatalog.LiRiverRunnerTemplate,
            TargetTemplateId: null,
            DeliverItemDefinitionId: ResourceDropRules.PlantFiberId,
            RequiredCount: 3,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 5,
            IsInvisible: false,
            CompletionMessage: "Solla knots the fiber. \"Floor south of here — Holy Wind up the Greatfather road.\""),

        new QuestDefinition(
            Id: PathOreParcelId,
            Title: "Adit Ore Parcel",
            Description: "Hauler Gorr on Kazan's Venture road wants Rough Stone for Floor smithies.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: SacredValleyPathNetworkCatalog.KazanOreHaulerTemplate,
            TargetTemplateId: null,
            DeliverItemDefinitionId: ResourceDropRules.RoughStoneId,
            RequiredCount: 3,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 6,
            IsInvisible: false,
            CompletionMessage: "Gorr loads the stone. \"Follow the north road out of the adit — Floor and Golden Sword share Venture.\""),

        new QuestDefinition(
            Id: PathBorderSalveId,
            Title: "Border Salve",
            Description: "Wayfarer Kett on the Venture Border needs a Healing Salve after a lizard scrap.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: SacredValleyPathNetworkCatalog.VentureWayfarerTemplate,
            TargetTemplateId: null,
            DeliverItemDefinitionId: "healing-salve",
            RequiredCount: 1,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 8,
            IsInvisible: false,
            CompletionMessage: "Kett smears the salve. \"Borders bite harder than clan hearts — watch the signs back to Kazan or Li.\"")
    ];

    public static IReadOnlyList<QuestDefinition> AllQuests => All;

    public static QuestDefinition? Get(string questId) =>
        All.FirstOrDefault(q => string.Equals(q.Id, questId, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<QuestDefinition> GetOfferedByTemplate(string templateId) =>
        All.Where(q => string.Equals(q.GiverNpcTemplateId, templateId, StringComparison.OrdinalIgnoreCase))
            .ToArray();

    /// <summary>
    /// Whether this character may see / accept the quest (completed gates + madra-bowl path type).
    /// Active/completed rows always remain visible for turn-in.
    /// </summary>
    public static bool IsEligibleToOffer(PlayerCharacter character, QuestDefinition def)
    {
        ArgumentNullException.ThrowIfNull(character);
        ArgumentNullException.ThrowIfNull(def);

        var rows = ParseProgress(character.QuestProgressJson);
        var existing = rows.FirstOrDefault(r =>
            string.Equals(r.QuestId, def.Id, StringComparison.OrdinalIgnoreCase));
        if (existing is not null &&
            (string.Equals(existing.Status, QuestStatuses.Active, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(existing.Status, QuestStatuses.Completed, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(def.RequiresCompletedQuestId))
        {
            var prior = rows.FirstOrDefault(r =>
                string.Equals(r.QuestId, def.RequiresCompletedQuestId, StringComparison.OrdinalIgnoreCase));
            if (prior is null ||
                !string.Equals(prior.Status, QuestStatuses.Completed, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        if (def.RequiresAnyCompletedQuestIds is { Count: > 0 })
        {
            var anyDone = def.RequiresAnyCompletedQuestIds.Any(id =>
            {
                var row = rows.FirstOrDefault(r =>
                    string.Equals(r.QuestId, id, StringComparison.OrdinalIgnoreCase));
                return row is not null &&
                       string.Equals(row.Status, QuestStatuses.Completed, StringComparison.OrdinalIgnoreCase);
            });
            if (!anyDone)
            {
                return false;
            }
        }

        if (string.IsNullOrWhiteSpace(def.RequiresPathType))
        {
            return true;
        }

        var revealed = MadraBowlReveal.Reveal(character);
        return string.Equals(revealed, def.RequiresPathType, StringComparison.OrdinalIgnoreCase);
    }

    public static List<PlayerQuestProgress> ParseProgress(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Trim() == "[]")
        {
            return new List<PlayerQuestProgress>();
        }

        try
        {
            return JsonSerializer.Deserialize<List<PlayerQuestProgress>>(json, JsonOptions)
                   ?? new List<PlayerQuestProgress>();
        }
        catch (JsonException)
        {
            return new List<PlayerQuestProgress>();
        }
    }

    public static string SerializeProgress(IEnumerable<PlayerQuestProgress> rows)
    {
        var ordered = rows
            .OrderBy(r => r.QuestId, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return JsonSerializer.Serialize(ordered, JsonOptions);
    }

    public static PlayerQuestProgress EnsureRow(PlayerCharacter character, string questId)
    {
        ArgumentNullException.ThrowIfNull(character);
        var list = ParseProgress(character.QuestProgressJson);
        var existing = list.FirstOrDefault(r =>
            string.Equals(r.QuestId, questId, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            return existing;
        }

        var def = Get(questId);
        var row = new PlayerQuestProgress
        {
            QuestId = questId,
            Status = def is { IsInvisible: true } ? QuestStatuses.Hidden : QuestStatuses.Available,
            Progress = 0,
            Discovered = def is not { IsInvisible: true }
        };
        list.Add(row);
        character.QuestProgressJson = SerializeProgress(list);
        return row;
    }

    public static void SaveRow(PlayerCharacter character, PlayerQuestProgress row)
    {
        ArgumentNullException.ThrowIfNull(character);
        ArgumentNullException.ThrowIfNull(row);
        var list = ParseProgress(character.QuestProgressJson);
        var idx = list.FindIndex(r =>
            string.Equals(r.QuestId, row.QuestId, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
        {
            list[idx] = row;
        }
        else
        {
            list.Add(row);
        }

        character.QuestProgressJson = SerializeProgress(list);
    }

    public static bool IsVisibleToClient(PlayerQuestProgress row, QuestDefinition def) =>
        !def.IsInvisible || row.Discovered ||
        string.Equals(row.Status, QuestStatuses.Completed, StringComparison.OrdinalIgnoreCase);

    public static QuestLogEntrySnapshot? ToVisibleSnapshot(
        PlayerQuestProgress row,
        QuestDefinition def,
        string? giverName)
    {
        if (!IsVisibleToClient(row, def))
        {
            return null;
        }

        return new QuestLogEntrySnapshot(
            QuestId: def.Id,
            Title: def.Title,
            Description: def.Description,
            Kind: def.Kind,
            Status: row.Status,
            Progress: row.Progress,
            RequiredCount: def.RequiredCount,
            GiverName: giverName);
    }
}
