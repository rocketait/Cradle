using System.Text.Json;
using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Per-faction reputation + single primary affiliation helpers.
/// Climb-first: join via unlock quest and/or rep grind; switch by completing another faction's join path.
/// </summary>
public static class FactionReputationRules
{
    public const int JoinReputationThreshold = 25;
    public const int SwitchBonusToFormer = 5;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    /// <summary>Joinable Sacred Valley factions (excludes clanless).</summary>
    public static IReadOnlyList<string> JoinableFactionIds { get; } =
    [
        AffiliationCatalog.Ids.Wei,
        AffiliationCatalog.Ids.Li,
        AffiliationCatalog.Ids.Kazan,
        AffiliationCatalog.Ids.HeavensGlory,
        AffiliationCatalog.Ids.GoldenSword,
        AffiliationCatalog.Ids.FallenLeaf,
        AffiliationCatalog.Ids.HolyWind
    ];

    public static string GetPrimaryFactionId(PlayerCharacter character)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (!string.IsNullOrWhiteSpace(character.SchoolId) &&
            AffiliationCatalog.Get(character.SchoolId) is { Kind: AffiliationKind.School } school)
        {
            return school.Id;
        }

        return AffiliationCatalog.NormalizeClanId(character.ClanId) ?? AffiliationCatalog.Ids.Clanless;
    }

    public static Dictionary<string, int> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Trim() is "{}" or "[]")
        {
            return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<string, int>>(json, JsonOptions);
            return parsed is null
                ? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, int>(parsed, StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public static string Serialize(IReadOnlyDictionary<string, int> map) =>
        JsonSerializer.Serialize(
            map.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase),
            JsonOptions);

    public static int Get(PlayerCharacter character, string factionId)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (string.IsNullOrWhiteSpace(factionId))
        {
            return 0;
        }

        var map = Parse(character.FactionReputationJson);
        return map.TryGetValue(factionId.Trim(), out var value) ? Math.Max(0, value) : 0;
    }

    public static int Add(PlayerCharacter character, string factionId, int delta)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (string.IsNullOrWhiteSpace(factionId) || delta == 0)
        {
            return Get(character, factionId);
        }

        var id = factionId.Trim();
        if (AffiliationCatalog.Get(id) is null ||
            string.Equals(id, AffiliationCatalog.Ids.Clanless, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        var map = Parse(character.FactionReputationJson);
        var next = Math.Max(0, map.GetValueOrDefault(id) + delta);
        map[id] = next;
        character.FactionReputationJson = Serialize(map);
        return next;
    }

    public static bool HasCompletedJoinUnlock(PlayerCharacter character, string factionId)
    {
        ArgumentNullException.ThrowIfNull(character);
        foreach (var def in QuestCatalog.AllQuests)
        {
            if (!string.Equals(def.UnlocksFactionJoinId, factionId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var row = QuestCatalog.ParseProgress(character.QuestProgressJson)
                .FirstOrDefault(r => string.Equals(r.QuestId, def.Id, StringComparison.OrdinalIgnoreCase));
            if (row is not null &&
                string.Equals(row.Status, QuestStatuses.Completed, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static bool CanJoin(PlayerCharacter character, string factionId, out string reason)
    {
        ArgumentNullException.ThrowIfNull(character);
        var def = AffiliationCatalog.Get(factionId);
        if (def is null ||
            string.Equals(def.Id, AffiliationCatalog.Ids.Clanless, StringComparison.OrdinalIgnoreCase))
        {
            reason = "Unknown faction.";
            return false;
        }

        var primary = GetPrimaryFactionId(character);
        if (string.Equals(primary, def.Id, StringComparison.OrdinalIgnoreCase))
        {
            reason = $"You already walk {def.PathName}.";
            return false;
        }

        if (HasCompletedJoinUnlock(character, def.Id))
        {
            reason = string.Empty;
            return true;
        }

        if (Get(character, def.Id) >= JoinReputationThreshold)
        {
            reason = string.Empty;
            return true;
        }

        reason =
            $"Earn {JoinReputationThreshold} reputation with {def.Name}, or finish their join quest, before induction.";
        return false;
    }

    /// <summary>
    /// Sets a single primary affiliation (clan clears school; school forces clanless).
    /// Former primary keeps reputation; small goodwill bump so returning later is easier.
    /// </summary>
    public static bool TrySetPrimaryFaction(PlayerCharacter character, string factionId, out string message)
    {
        ArgumentNullException.ThrowIfNull(character);
        var def = AffiliationCatalog.Get(factionId);
        if (def is null ||
            string.Equals(def.Id, AffiliationCatalog.Ids.Clanless, StringComparison.OrdinalIgnoreCase))
        {
            message = "Unknown faction.";
            return false;
        }

        if (!CanJoin(character, def.Id, out var gateReason))
        {
            message = gateReason;
            return false;
        }

        var former = GetPrimaryFactionId(character);
        if (!string.Equals(former, AffiliationCatalog.Ids.Clanless, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(former, def.Id, StringComparison.OrdinalIgnoreCase))
        {
            Add(character, former, SwitchBonusToFormer);
        }

        if (def.Kind == AffiliationKind.School)
        {
            character.ClanId = AffiliationCatalog.Ids.Clanless;
            character.SchoolId = def.Id;
        }
        else
        {
            character.ClanId = def.Id;
            character.SchoolId = null;
        }

        // Induction itself earns a little standing.
        Add(character, def.Id, 5);
        message = $"Primary affiliation set to {def.Name} ({def.PathName}).";
        return true;
    }

    public static bool HasTeachUnlock(PlayerCharacter character, string unlockId)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (string.IsNullOrWhiteSpace(unlockId))
        {
            return false;
        }

        return DiscoveryArts.ParseIds(character.UnlockedTeachIdsJson)
            .Contains(unlockId.Trim());
    }

    public static bool TryAddTeachUnlock(PlayerCharacter character, string unlockId)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (string.IsNullOrWhiteSpace(unlockId))
        {
            return false;
        }

        var set = DiscoveryArts.ParseIds(character.UnlockedTeachIdsJson);
        if (!set.Add(unlockId.Trim()))
        {
            return false;
        }

        character.UnlockedTeachIdsJson = DiscoveryArts.SerializeIds(set);
        return true;
    }
}
