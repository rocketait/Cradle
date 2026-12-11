using System.Text.RegularExpressions;

namespace Game.Core.Simulation;

/// <summary>
/// A named, SQL-persisted Game Balance &amp; Tuning preset stored in <c>dbo.ServerConfigs</c>
/// under <c>TuningPreset:&lt;id&gt;:*</c>. Editing values while a preset is active updates that preset
/// in SQL so switching between presets (e.g. Fast Testing vs. Balanced) preserves your tweaks.
/// </summary>
public sealed record TuningPreset(
    string Id,
    string Name,
    bool IsBuiltIn,
    GameTuningOptions Values);

/// <summary>
/// Snapshot returned to the Admin Console containing the active preset ID, live tuning values,
/// and all saved SQL presets.
/// </summary>
public sealed record TuningStateSnapshot(
    string ActivePresetId,
    GameTuningOptions ActiveTuning,
    IReadOnlyList<TuningPreset> Presets);

/// <summary>
/// Pure helper for built-in preset factory defaults and SQL <c>ServerConfigs</c> serialization
/// (each tuning property is stored as its own key, avoiding column length ceilings and keeping SQL human-editable).
/// </summary>
public static partial class TuningPresetStore
{
    public const string ActivePresetConfigKey = "ActiveTuningPreset";
    public const string PresetKeyPrefix = "TuningPreset:";
    public const string DefaultPresetId = "balanced";

    public static IReadOnlyList<TuningPreset> BuildFactoryPresets() =>
    [
        new TuningPreset(
            Id: "balanced",
            Name: "Balanced",
            IsBuiltIn: true,
            Values: GameTuningOptions.Default),
        new TuningPreset(
            Id: "cradle-tiers",
            Name: "Cradle Steep Tiers",
            IsBuiltIn: true,
            Values: GameTuningOptions.Default with
            {
                DensityDamageExponent = 3.0f,
                DensityStepPerStage = 0.95f,
                AbilityDamageMultiplier = 0.85f
            }),
        new TuningPreset(
            Id: "fast-test",
            Name: "Fast Testing",
            IsBuiltIn: true,
            Values: GameTuningOptions.Default with
            {
                StrainMultiplier = 0.45f,
                ChannelRecoveryMultiplier = 2.5f,
                BurnLockoutSeconds = 3.0f,
                PassiveMadraRegenMultiplier = 4.0f,
                CyclingIntakeMultiplier = 2.5f,
                FocusSpeedMultiplier = 15.0f,
                MadraCapExpansionMultiplier = 3.0f,
                AffinityShiftSpeedMultiplier = 3.0f,
                MoveSpeedMultiplier = 1.5f,
                SkillCooldownMultiplier = 0.65f,
                AuraRegenMultiplier = 3.0f
            })
    ];

    public static TuningPreset? GetFactoryPreset(string presetId) =>
        BuildFactoryPresets().FirstOrDefault(p =>
            string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase));

    public static string NormalizeId(string rawNameOrId)
    {
        var trimmed = (rawNameOrId ?? string.Empty).Trim().ToLowerInvariant();
        var slug = NonSlugRegex().Replace(trimmed, "-").Trim('-');
        if (slug.Length > 36)
        {
            slug = slug[..36].Trim('-');
        }
        return slug;
    }

    public static string GetPrefixForPreset(string presetId) =>
        $"{PresetKeyPrefix}{NormalizeId(presetId)}:";

    /// <summary>
    /// Converts a single <see cref="TuningPreset"/> into <c>dbo.ServerConfigs</c> key/value pairs.
    /// </summary>
    public static Dictionary<string, string> ToConfigEntries(TuningPreset preset)
    {
        var id = NormalizeId(preset.Id);
        var prefix = $"{PresetKeyPrefix}{id}:";
        var entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [prefix + "Name"] = string.IsNullOrWhiteSpace(preset.Name) ? id : preset.Name.Trim(),
            [prefix + "BuiltIn"] = preset.IsBuiltIn ? "true" : "false"
        };

        foreach (var (key, value) in preset.Values.ToConfigDictionary())
        {
            var propName = key.StartsWith(GameTuningOptions.KeyPrefix, StringComparison.OrdinalIgnoreCase)
                ? key[GameTuningOptions.KeyPrefix.Length..]
                : key;
            entries[prefix + propName] = value;
        }

        return entries;
    }

    /// <summary>
    /// Reads all saved <see cref="TuningPreset"/> entries from a <c>dbo.ServerConfigs</c> dictionary.
    /// Built-in presets appear first in canonical order, followed by custom presets alphabetically.
    /// </summary>
    public static IReadOnlyList<TuningPreset> LoadPresetsFromConfigs(IReadOnlyDictionary<string, string>? configs)
    {
        if (configs is null || configs.Count == 0)
        {
            return Array.Empty<TuningPreset>();
        }

        var grouped = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in configs)
        {
            if (!key.StartsWith(PresetKeyPrefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var remainder = key[PresetKeyPrefix.Length..];
            var colonIdx = remainder.IndexOf(':');
            if (colonIdx <= 0 || colonIdx >= remainder.Length - 1)
            {
                continue;
            }

            var id = NormalizeId(remainder[..colonIdx]);
            var field = remainder[(colonIdx + 1)..];
            if (string.IsNullOrEmpty(id))
            {
                continue;
            }

            if (!grouped.TryGetValue(id, out var map))
            {
                map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                grouped[id] = map;
            }

            map[field] = value;
        }

        var factoryOrder = BuildFactoryPresets()
            .Select((p, idx) => (p.Id, idx))
            .ToDictionary(x => x.Id, x => x.idx, StringComparer.OrdinalIgnoreCase);

        var presets = new List<TuningPreset>(grouped.Count);
        foreach (var (id, fields) in grouped)
        {
            var name = fields.TryGetValue("Name", out var rawName) && !string.IsNullOrWhiteSpace(rawName)
                ? rawName.Trim()
                : id;
            var isBuiltIn = fields.TryGetValue("BuiltIn", out var rawBuiltIn)
                ? string.Equals(rawBuiltIn, "true", StringComparison.OrdinalIgnoreCase)
                : factoryOrder.ContainsKey(id);

            // Re-prefix fields with "Tuning:" so GameTuningOptions.FromConfigDictionary parses & sanitizes them cleanly.
            var tuningDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (field, val) in fields)
            {
                if (!field.Equals("Name", StringComparison.OrdinalIgnoreCase) &&
                    !field.Equals("BuiltIn", StringComparison.OrdinalIgnoreCase))
                {
                    tuningDict[GameTuningOptions.KeyPrefix + field] = val;
                }
            }

            presets.Add(new TuningPreset(
                Id: id,
                Name: name,
                IsBuiltIn: isBuiltIn,
                Values: GameTuningOptions.FromConfigDictionary(tuningDict)));
        }

        return presets
            .OrderBy(p => factoryOrder.TryGetValue(p.Id, out var ord) ? ord : 1000)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlugRegex();
}
