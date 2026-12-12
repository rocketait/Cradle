using System.Globalization;
using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Per-skill overrides for XP and effect strength. Null fields mean "use global <see cref="GameTuningOptions"/>".
/// Persisted under <c>SkillTune:&lt;skillId&gt;:*</c> in ServerConfigs.
/// </summary>
public sealed record SkillTuningEntry(
    string SkillId,
    float XpGainMultiplier = 1f,
    float? SpeedBonusAtCap = null,
    float? YieldBonusAtCap = null,
    float? QualityBonusAtCap = null,
    float? SoftGateLevel = null,
    float? SoftGatePenalty = null,
    float? BaseCastSeconds = null)
{
    public SkillTuningEntry Sanitize()
    {
        var id = string.IsNullOrWhiteSpace(SkillId) ? string.Empty : SkillId.Trim();
        return new SkillTuningEntry(
            SkillId: id,
            XpGainMultiplier: Clamp(XpGainMultiplier, 0f, 100f, 1f),
            SpeedBonusAtCap: ClampOpt(SpeedBonusAtCap, 0f, 5f),
            YieldBonusAtCap: ClampOpt(YieldBonusAtCap, 0f, 5f),
            QualityBonusAtCap: ClampOpt(QualityBonusAtCap, 0f, 5f),
            SoftGateLevel: ClampOpt(SoftGateLevel, 1f, 200f),
            SoftGatePenalty: ClampOpt(SoftGatePenalty, 1f, 5f),
            BaseCastSeconds: ClampOpt(BaseCastSeconds, 0.05f, 60f));
    }

    private static float Clamp(float value, float min, float max, float fallback) =>
        float.IsNaN(value) || float.IsInfinity(value) ? fallback : Math.Clamp(value, min, max);

    private static float? ClampOpt(float? value, float min, float max)
    {
        if (value is null || float.IsNaN(value.Value) || float.IsInfinity(value.Value))
        {
            return null;
        }

        return Math.Clamp(value.Value, min, max);
    }
}

/// <summary>
/// Loads/saves per-skill tuning from ServerConfigs and resolves effective values for <see cref="SkillRules"/>.
/// </summary>
public static class SkillTuningStore
{
    public const string KeyPrefix = "SkillTune:";

    public static float DefaultCastSecondsForAction(string actionKind) => actionKind switch
    {
        SkillActionKinds.Dig => 1.4f,
        SkillActionKinds.Raise => 1.4f,
        SkillActionKinds.Flatten => 1.8f,
        SkillActionKinds.BuildWood or SkillActionKinds.BuildStone => 2.5f,
        SkillActionKinds.RepairWood or SkillActionKinds.RepairStone => ResourceDropRules.DefaultRepairCastSeconds,
        SkillActionKinds.Mine => 0.8f,
        _ => 1.5f
    };

    public static IReadOnlyList<SkillTuningEntry> BuildDefaults() =>
        SkillCatalog.AllDefinitions
            .Select(d => new SkillTuningEntry(SkillId: d.Id).Sanitize())
            .ToArray();

    public static SkillDefinitionView ToView(SkillDefinition def) =>
        new(
            Id: def.Id,
            Name: def.Name,
            ParentId: def.ParentId,
            Description: def.Description,
            EffectsMask: (int)def.Effects,
            SoftGateLevel: def.SoftGateLevel,
            RevealRequiresParentLevel: def.RevealRequiresParentLevel,
            IsSacredArtsMirror: def.IsSacredArtsMirror,
            SortOrder: def.SortOrder);

    public static Dictionary<string, string> ToConfigDictionary(IEnumerable<SkillTuningEntry> entries)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in entries)
        {
            var e = raw.Sanitize();
            if (string.IsNullOrWhiteSpace(e.SkillId))
            {
                continue;
            }

            var p = KeyPrefix + e.SkillId + ":";
            result[p + "XpGainMultiplier"] = Format(e.XpGainMultiplier);
            WriteOpt(result, p + "SpeedBonusAtCap", e.SpeedBonusAtCap);
            WriteOpt(result, p + "YieldBonusAtCap", e.YieldBonusAtCap);
            WriteOpt(result, p + "QualityBonusAtCap", e.QualityBonusAtCap);
            WriteOpt(result, p + "SoftGateLevel", e.SoftGateLevel);
            WriteOpt(result, p + "SoftGatePenalty", e.SoftGatePenalty);
            WriteOpt(result, p + "BaseCastSeconds", e.BaseCastSeconds);
        }

        return result;
    }

    public static IReadOnlyDictionary<string, SkillTuningEntry> FromConfigDictionary(
        IReadOnlyDictionary<string, string>? configs)
    {
        var map = new Dictionary<string, SkillTuningEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var def in SkillCatalog.AllDefinitions)
        {
            map[def.Id] = ReadOne(configs, def.Id);
        }

        return map;
    }

    public static SkillTuningEntry Get(
        IReadOnlyDictionary<string, SkillTuningEntry>? map,
        string skillId)
    {
        if (map is not null && map.TryGetValue(skillId, out var entry))
        {
            return entry.Sanitize();
        }

        return new SkillTuningEntry(skillId).Sanitize();
    }

    public static float ResolveXpGainMultiplier(
        GameTuningOptions tuning,
        SkillTuningEntry? skill) =>
        tuning.SkillXpGainMultiplier * (skill?.XpGainMultiplier ?? 1f);

    public static float ResolveSpeedBonus(GameTuningOptions tuning, SkillTuningEntry? skill) =>
        skill?.SpeedBonusAtCap ?? tuning.SkillSpeedBonusAtCap;

    public static float ResolveYieldBonus(GameTuningOptions tuning, SkillTuningEntry? skill) =>
        skill?.YieldBonusAtCap ?? tuning.SkillYieldBonusAtCap;

    public static float ResolveQualityBonus(GameTuningOptions tuning, SkillTuningEntry? skill) =>
        skill?.QualityBonusAtCap ?? tuning.SkillQualityBonusAtCap;

    public static float ResolveSoftGateLevel(SkillDefinition def, SkillTuningEntry? skill) =>
        skill?.SoftGateLevel ?? def.SoftGateLevel;

    public static float ResolveSoftGatePenalty(GameTuningOptions tuning, SkillTuningEntry? skill) =>
        skill?.SoftGatePenalty ?? tuning.SkillSoftGatePenalty;

    public static float ResolveBaseCastSeconds(string actionKind, SkillTuningEntry? skill)
    {
        if (skill?.BaseCastSeconds is float cast && cast > 0.05f)
        {
            return cast;
        }

        return DefaultCastSecondsForAction(actionKind);
    }

    private static SkillTuningEntry ReadOne(IReadOnlyDictionary<string, string>? configs, string skillId)
    {
        if (configs is null || configs.Count == 0)
        {
            return new SkillTuningEntry(skillId).Sanitize();
        }

        var p = KeyPrefix + skillId + ":";
        return new SkillTuningEntry(
            SkillId: skillId,
            XpGainMultiplier: ReadFloat(configs, p + "XpGainMultiplier", 1f),
            SpeedBonusAtCap: ReadOpt(configs, p + "SpeedBonusAtCap"),
            YieldBonusAtCap: ReadOpt(configs, p + "YieldBonusAtCap"),
            QualityBonusAtCap: ReadOpt(configs, p + "QualityBonusAtCap"),
            SoftGateLevel: ReadOpt(configs, p + "SoftGateLevel"),
            SoftGatePenalty: ReadOpt(configs, p + "SoftGatePenalty"),
            BaseCastSeconds: ReadOpt(configs, p + "BaseCastSeconds")).Sanitize();
    }

    private static void WriteOpt(Dictionary<string, string> dict, string key, float? value)
    {
        if (value is null)
        {
            return;
        }

        dict[key] = Format(value.Value);
    }

    private static float ReadFloat(IReadOnlyDictionary<string, string> configs, string key, float fallback)
    {
        if (configs.TryGetValue(key, out var raw) &&
            float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) &&
            !float.IsNaN(parsed) && !float.IsInfinity(parsed))
        {
            return parsed;
        }

        return fallback;
    }

    private static float? ReadOpt(IReadOnlyDictionary<string, string> configs, string key)
    {
        if (!configs.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) &&
            !float.IsNaN(parsed) && !float.IsInfinity(parsed))
        {
            return parsed;
        }

        return null;
    }

    private static string Format(float value) =>
        MathF.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture);
}

/// <summary>
/// Admin/API snapshot of catalog skills plus their live per-skill tuning.
/// </summary>
public sealed record SkillTuningStateSnapshot(
    IReadOnlyList<SkillDefinitionView> Catalog,
    IReadOnlyList<SkillTuningEntry> Entries);

public sealed record SkillDefinitionView(
    string Id,
    string Name,
    string? ParentId,
    string Description,
    int EffectsMask,
    float SoftGateLevel,
    float? RevealRequiresParentLevel,
    bool IsSacredArtsMirror,
    int SortOrder);

public sealed record SaveSkillTuningRequest(IReadOnlyList<SkillTuningEntry>? Entries);
