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

    /// <summary>Early CoreDensity target for family First Boil (climb-first; far below Copper 100).</summary>
    public const int FirstBoilDensityTarget = 8;

    public const string WeiFirstBoilId = "wei-first-boil";
    public const string LiFirstBoilId = "li-first-boil";
    public const string KazanFirstBoilId = "kazan-first-boil";

    public const string WeiPathLightId = "wei-path-light-ember";
    public const string WeiPathDreamsId = "wei-path-dream-veil";
    public const string LiPathVenomId = "li-path-serpent-coil";
    public const string KazanPathEarthId = "kazan-path-stone-breath";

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

        // --- Family First Boil (all staying starter towns) ---
        new QuestDefinition(
            Id: WeiFirstBoilId,
            Title: "First Boil",
            Description:
                "Kelsa Wei wants you to Focus at home until your madra begins to boil — Core Density 8. " +
                "Take bread and spirit water from the family chest if you need them.",
            Kind: QuestKinds.Focus,
            GiverNpcTemplateId: "wei-villager-kelsa",
            TargetTemplateId: null,
            DeliverItemDefinitionId: null,
            RequiredCount: FirstBoilDensityTarget,
            RewardItemDefinitionId: ResourceDropRules.TrailBreadId,
            RewardQuantity: 1,
            RewardScales: 3,
            IsInvisible: false,
            CompletionMessage:
                "Kelsa grins. \"It boiled. Eat from the chest, then pick a line — Light or Dreams — " +
                "before Aunt Whisper names the White Fox.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.Wei,
            RewardReputationAmount: 4,
            RewardCyclingIds: [CyclingTechniques.StillWater],
            RewardUnlockTeachId: CyclingTechniques.StillWater),

        new QuestDefinition(
            Id: LiFirstBoilId,
            Title: "First Boil",
            Description:
                "Saet Li wants you to Focus under the river cottage until Density 8 — first boil before Venom coils. " +
                "Family hospitality chest holds stew and water.",
            Kind: QuestKinds.Focus,
            GiverNpcTemplateId: "li-villager-saet",
            TargetTemplateId: null,
            DeliverItemDefinitionId: null,
            RequiredCount: FirstBoilDensityTarget,
            RewardItemDefinitionId: ResourceDropRules.SimpleStewId,
            RewardQuantity: 1,
            RewardScales: 3,
            IsInvisible: false,
            CompletionMessage:
                "Saet nods. \"Boiled clean. Cycle Venom when the mist thickens, then take Serpent Coil to Markuth-Line.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.Li,
            RewardReputationAmount: 4,
            RewardCyclingIds: [CyclingTechniques.RavenousDraw],
            RewardUnlockTeachId: CyclingTechniques.RavenousDraw),

        new QuestDefinition(
            Id: KazanFirstBoilId,
            Title: "First Boil",
            Description:
                "Mira Kazan wants you to Focus until Density 8 — stone-breath boil before the mine tithe. " +
                "Bread and flasks wait in the family chest.",
            Kind: QuestKinds.Focus,
            GiverNpcTemplateId: "kazan-villager-mira",
            TargetTemplateId: null,
            DeliverItemDefinitionId: null,
            RequiredCount: FirstBoilDensityTarget,
            RewardItemDefinitionId: ResourceDropRules.TrailBreadId,
            RewardQuantity: 1,
            RewardScales: 3,
            IsInvisible: false,
            CompletionMessage:
                "Mira thumps the floor. \"It boiled. Breathe Earth next — Stone Breath — then tithe to Brann.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.Kazan,
            RewardReputationAmount: 4,
            RewardCyclingIds: [CyclingTechniques.Wellspring],
            RewardUnlockTeachId: CyclingTechniques.Wellspring),

        // --- Path-appropriate early lines (after First Boil; soft-gated by madra aspect) ---
        new QuestDefinition(
            Id: WeiPathLightId,
            Title: "Fox Ember",
            Description:
                "Your madra leans Light. Bring Orus Fruit from the family chest to Kelsa — then seek Aunt Whisper for Fox Favor.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: "wei-villager-kelsa",
            TargetTemplateId: null,
            DeliverItemDefinitionId: "orus-fruit",
            RequiredCount: 1,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 2,
            IsInvisible: false,
            CompletionMessage:
                "Kelsa pockets the fruit. \"Light first — Whisper-Taught keeps Fox Favor. Take the White Fox line.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.Wei,
            RewardReputationAmount: 6,
            RequiresCompletedQuestId: WeiFirstBoilId,
            RequiresAspect: AuraAspects.Light,
            AllowWhilePure: true),

        new QuestDefinition(
            Id: WeiPathDreamsId,
            Title: "Dream Veil",
            Description:
                "Your madra leans Dreams. Bring Plant Fiber for a practice veil to Kelsa — then Aunt Whisper for Fox Favor.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: "wei-villager-kelsa",
            TargetTemplateId: null,
            DeliverItemDefinitionId: ResourceDropRules.PlantFiberId,
            RequiredCount: 2,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 2,
            IsInvisible: false,
            CompletionMessage:
                "Kelsa knots the fiber. \"Dreams first — Whisper-Taught still holds Fox Favor. Soft steps.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.Wei,
            RewardReputationAmount: 6,
            RequiresCompletedQuestId: WeiFirstBoilId,
            RequiresAspect: AuraAspects.Dreams,
            AllowWhilePure: true),

        new QuestDefinition(
            Id: LiPathVenomId,
            Title: "Serpent Coil",
            Description:
                "After your first boil, bring Herb Tonic to Saet — Venom line practice before Cousin Markuth-Line's Serpent Gift.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: "li-villager-saet",
            TargetTemplateId: null,
            DeliverItemDefinitionId: ResourceDropRules.HerbTonicId,
            RequiredCount: 1,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 2,
            IsInvisible: false,
            CompletionMessage:
                "Saet sniffs the tonic. \"Venom answers. Markuth-Line waits with Serpent Gift when you're ready.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.Li,
            RewardReputationAmount: 6,
            RequiresCompletedQuestId: LiFirstBoilId,
            RequiresAspect: AuraAspects.Venom,
            AllowWhilePure: true),

        new QuestDefinition(
            Id: KazanPathEarthId,
            Title: "Stone Breath",
            Description:
                "After your first boil, bring Rough Stone to Mira — Earth breath before Heartstone's Ore Tithe.",
            Kind: QuestKinds.Deliver,
            GiverNpcTemplateId: "kazan-villager-mira",
            TargetTemplateId: null,
            DeliverItemDefinitionId: ResourceDropRules.RoughStoneId,
            RequiredCount: 3,
            RewardItemDefinitionId: null,
            RewardQuantity: 0,
            RewardScales: 2,
            IsInvisible: false,
            CompletionMessage:
                "Mira weighs the stone. \"Earth in the lungs. Brann's Ore Tithe is next when you climb.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.Kazan,
            RewardReputationAmount: 6,
            RequiresCompletedQuestId: KazanFirstBoilId,
            RequiresAspect: AuraAspects.Earth,
            AllowWhilePure: true),

        // --- Sacred Valley faction join + teach lessons (after path line when gated) ---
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
            RequiresAnyCompletedQuestIds: [WeiPathLightId, WeiPathDreamsId]),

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
            RequiresCompletedQuestId: LiPathVenomId),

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
            CompletionMessage: "Brann stacks the stone. \"Mountain's Heart remembers tithes. Induction is yours to ask.\"",
            RewardReputationFactionId: AffiliationCatalog.Ids.Kazan,
            RewardReputationAmount: 20,
            UnlocksFactionJoinId: AffiliationCatalog.Ids.Kazan,
            RequiresCompletedQuestId: KazanPathEarthId),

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
            RewardCyclingIds: null)
    ];

    public static IReadOnlyList<QuestDefinition> AllQuests => All;

    public static QuestDefinition? Get(string questId) =>
        All.FirstOrDefault(q => string.Equals(q.Id, questId, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<QuestDefinition> GetOfferedByTemplate(string templateId) =>
        All.Where(q => string.Equals(q.GiverNpcTemplateId, templateId, StringComparison.OrdinalIgnoreCase))
            .ToArray();

    /// <summary>
    /// Whether this character may see / accept the quest (completed gates + soft aspect path lines).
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

        if (string.IsNullOrWhiteSpace(def.RequiresAspect))
        {
            return true;
        }

        var mix = CoreAspectMix.Parse(character.EnsureActiveCore().AspectCompositionJson);
        if (CoreAspectMix.IsPure(mix))
        {
            return def.AllowWhilePure;
        }

        var dominant = CoreAspectMix.GetDominantAspect(mix);
        return string.Equals(dominant, def.RequiresAspect, StringComparison.OrdinalIgnoreCase);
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
