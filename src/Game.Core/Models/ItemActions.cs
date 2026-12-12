using System.Text.Json;
using System.Text.Json.Serialization;

namespace Game.Core.Models;

/// <summary>
/// Kind of interactive action an <see cref="ItemDefinition"/> can expose (weapons, tools, etc.).
/// Persisted inside <see cref="ItemDefinition.ActionsJson"/> so SQL remains authoritative.
/// </summary>
public static class ItemActionKinds
{
    public const string Attack = "Attack";
    public const string Dig = "Dig";
    public const string Flatten = "Flatten";
    public const string Raise = "Raise";
    public const string Mine = "Mine";
    public const string Repair = "Repair";
    public const string Build = "Build";

    public static bool IsValid(string? kind) =>
        !string.IsNullOrWhiteSpace(kind) &&
        (string.Equals(kind.Trim(), Attack, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(kind.Trim(), Dig, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(kind.Trim(), Flatten, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(kind.Trim(), Raise, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(kind.Trim(), Mine, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(kind.Trim(), Repair, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(kind.Trim(), Build, StringComparison.OrdinalIgnoreCase));

    public static string Normalize(string? kind)
    {
        var trimmed = kind?.Trim();
        if (string.Equals(trimmed, Dig, StringComparison.OrdinalIgnoreCase)) return Dig;
        if (string.Equals(trimmed, Flatten, StringComparison.OrdinalIgnoreCase)) return Flatten;
        if (string.Equals(trimmed, Raise, StringComparison.OrdinalIgnoreCase)) return Raise;
        if (string.Equals(trimmed, Mine, StringComparison.OrdinalIgnoreCase)) return Mine;
        if (string.Equals(trimmed, Repair, StringComparison.OrdinalIgnoreCase)) return Repair;
        if (string.Equals(trimmed, Build, StringComparison.OrdinalIgnoreCase)) return Build;
        return Attack;
    }
}

/// <summary>
/// One usable action bound to an item definition (e.g. sword Slash, shovel Dig/Flatten).
/// </summary>
public sealed record ItemActionSpec(
    string Id,
    string Label,
    string Kind,
    float Power = 25f,
    float Range = 1.5f,
    string? Aspect = null,
    float CooldownSeconds = 0.6f,
    /// <summary>Wind-up before the action applies (0 = instant). Used by Repair.</summary>
    float CastSeconds = 0f);

/// <summary>
/// Client-facing action row returned inside inventory item views.
/// </summary>
public sealed record ItemActionView(
    string Id,
    string Label,
    string Kind,
    float Power,
    float Range,
    string? Aspect,
    float CooldownSeconds,
    float CastSeconds);

/// <summary>
/// Serialize / parse <see cref="ItemDefinition.ActionsJson"/> for weapons and tools.
/// </summary>
public static class ItemActionCatalog
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false
    };

    public static string Serialize(IEnumerable<ItemActionSpec> actions)
    {
        var list = NormalizeList(actions);
        return JsonSerializer.Serialize(list, JsonOptions);
    }

    public static IReadOnlyList<ItemActionSpec> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Array.Empty<ItemActionSpec>();
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<List<ItemActionSpec>>(json, JsonOptions);
            return NormalizeList(parsed ?? Enumerable.Empty<ItemActionSpec>());
        }
        catch (JsonException)
        {
            return Array.Empty<ItemActionSpec>();
        }
    }

    public static ItemActionSpec? Find(string? json, string actionId) =>
        Parse(json).FirstOrDefault(a => string.Equals(a.Id, actionId, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<ItemActionView> ToViews(string? json) =>
        Parse(json)
            .Select(a => new ItemActionView(
                a.Id,
                a.Label,
                a.Kind,
                a.Power,
                a.Range,
                a.Aspect,
                a.CooldownSeconds,
                a.CastSeconds))
            .ToList();

    private static IReadOnlyList<ItemActionSpec> NormalizeList(IEnumerable<ItemActionSpec> actions)
    {
        var result = new List<ItemActionSpec>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in actions)
        {
            if (raw is null || string.IsNullOrWhiteSpace(raw.Id) || string.IsNullOrWhiteSpace(raw.Label))
            {
                continue;
            }

            if (!ItemActionKinds.IsValid(raw.Kind))
            {
                continue;
            }

            var id = raw.Id.Trim();
            if (!seen.Add(id))
            {
                continue;
            }

            result.Add(new ItemActionSpec(
                Id: id,
                Label: raw.Label.Trim(),
                Kind: ItemActionKinds.Normalize(raw.Kind),
                Power: Math.Clamp(raw.Power, 1f, 500f),
                Range: Math.Clamp(raw.Range, 0.5f, 8f),
                Aspect: string.IsNullOrWhiteSpace(raw.Aspect) ? null : AuraAspects.Normalize(raw.Aspect),
                CooldownSeconds: Math.Clamp(raw.CooldownSeconds, 0.15f, 10f),
                CastSeconds: Math.Clamp(raw.CastSeconds, 0f, 12f)));
        }

        return result;
    }
}
