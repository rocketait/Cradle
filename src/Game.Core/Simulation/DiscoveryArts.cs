using System.Text.Json;
using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Parse/serialize helpers for NPC-taught Sacred Arts knowledge (techniques + cycling).
/// Mirrors <see cref="CraftRecipeCatalog"/> discovery lists — climb-first, anti-wiki.
/// </summary>
public static class DiscoveryArts
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    public static HashSet<string> ParseIds(string? json)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(json))
        {
            return set;
        }

        try
        {
            var arr = JsonSerializer.Deserialize<string[]>(json);
            if (arr is null)
            {
                return set;
            }

            foreach (var id in arr)
            {
                if (!string.IsNullOrWhiteSpace(id))
                {
                    set.Add(id.Trim());
                }
            }
        }
        catch
        {
            // Malformed JSON → empty set.
        }

        return set;
    }

    public static string SerializeIds(IEnumerable<string> ids) =>
        JsonSerializer.Serialize(
            ids.Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            JsonOptions);

    public static bool HasTechnique(PlayerCharacter character, string techniqueId) =>
        ParseIds(character.DiscoveredTechniqueIdsJson)
            .Contains(techniqueId);

    public static bool HasCycling(PlayerCharacter character, string cyclingId) =>
        string.Equals(cyclingId, CyclingTechniques.Balanced, StringComparison.OrdinalIgnoreCase) ||
        ParseIds(character.DiscoveredCyclingIdsJson).Contains(cyclingId);

    public static bool TryDiscoverTechnique(PlayerCharacter character, string techniqueId)
    {
        if (string.IsNullOrWhiteSpace(techniqueId) || TechniqueCatalog.GetById(techniqueId) is null)
        {
            return false;
        }

        var set = ParseIds(character.DiscoveredTechniqueIdsJson);
        if (!set.Add(techniqueId.Trim()))
        {
            return false;
        }

        character.DiscoveredTechniqueIdsJson = SerializeIds(set);
        return true;
    }

    public static bool TryDiscoverCycling(PlayerCharacter character, string cyclingId)
    {
        if (string.IsNullOrWhiteSpace(cyclingId) || !CyclingTechniques.IsValid(cyclingId))
        {
            return false;
        }

        var normalized = CyclingTechniques.Normalize(cyclingId);
        if (string.Equals(normalized, CyclingTechniques.Balanced, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var set = ParseIds(character.DiscoveredCyclingIdsJson);
        if (!set.Add(normalized))
        {
            return false;
        }

        character.DiscoveredCyclingIdsJson = SerializeIds(set);
        return true;
    }

    public static IReadOnlyList<string> GetKnownCyclingIds(PlayerCharacter character, bool isAdmin)
    {
        if (isAdmin)
        {
            return CyclingTechniques.All.Select(d => d.Id).ToArray();
        }

        var set = ParseIds(character.DiscoveredCyclingIdsJson);
        set.Add(CyclingTechniques.Balanced);
        return set.OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
