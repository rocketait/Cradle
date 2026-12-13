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
            CompletionMessage: "Elder Mira warms her hands on the wood. \"You noticed without being asked. That matters.\"")
    ];

    public static IReadOnlyList<QuestDefinition> AllQuests => All;

    public static QuestDefinition? Get(string questId) =>
        All.FirstOrDefault(q => string.Equals(q.Id, questId, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<QuestDefinition> GetOfferedByTemplate(string templateId) =>
        All.Where(q => string.Equals(q.GiverNpcTemplateId, templateId, StringComparison.OrdinalIgnoreCase))
            .ToArray();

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
