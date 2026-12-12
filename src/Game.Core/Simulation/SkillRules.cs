using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Deterministic XP, level curve, soft/hard gates, and Speed/Yield/Quality multipliers for trade skills.
/// </summary>
public static class SkillRules
{
    public readonly record struct ActionModifiers(
        float DurationMultiplier,
        float YieldMultiplier,
        float QualityMultiplier,
        bool IsHardLocked);

    public readonly record struct SkillLevelUpEvent(string SkillId, string SkillName, float NewLevel);

    public static float XpToNextLevel(float level, GameTuningOptions? tuning = null)
    {
        var t = tuning ?? GameTuningOptions.Default;
        var lvl = Math.Clamp(level, 1f, t.SkillMaxLevel);
        return MathF.Max(1f, t.SkillXpCurveBase * MathF.Pow(lvl, t.SkillXpCurveExponent));
    }

    public static float GetSkillValue(PlayerCharacter character, string skillId)
    {
        SkillCatalog.EnsurePlayerSkills(character);
        var row = character.Skills.FirstOrDefault(s =>
            string.Equals(s.SkillId, skillId, StringComparison.OrdinalIgnoreCase));
        return row?.Value ?? 1f;
    }

    public static float ProgressToNext(PlayerCharacter character, string skillId, GameTuningOptions? tuning = null)
    {
        var t = tuning ?? GameTuningOptions.Default;
        var row = SkillCatalog.GetOrCreate(character, skillId);
        if (row.Value >= t.SkillMaxLevel - 0.001f)
        {
            return 1f;
        }

        var need = XpToNextLevel(row.Value, t);
        return need <= 0f ? 1f : Math.Clamp(row.Experience / need, 0f, 1f);
    }

    public static bool IsSkillVisible(PlayerCharacter character, SkillDefinition def)
    {
        if (def.RevealRequiresParentLevel is null || string.IsNullOrWhiteSpace(def.ParentId))
        {
            return true;
        }

        var parentLevel = GetSkillValue(character, def.ParentId);
        return parentLevel + 0.001f >= def.RevealRequiresParentLevel.Value;
    }

    /// <summary>
    /// Grants XP for a tagged action. Returns any whole-level ups that occurred (primary and/or parent).
    /// </summary>
    public static IReadOnlyList<SkillLevelUpEvent> GrantActionXp(
        PlayerCharacter character,
        string actionKind,
        GameTuningOptions? tuning = null,
        IReadOnlyDictionary<string, SkillTuningEntry>? skillTuning = null,
        float difficultyScale = 1f)
    {
        var binding = SkillCatalog.GetActionBinding(actionKind);
        if (binding is null)
        {
            return Array.Empty<SkillLevelUpEvent>();
        }

        var t = (tuning ?? GameTuningOptions.Default).Sanitize();
        var primaryTune = SkillTuningStore.Get(skillTuning, binding.PrimarySkillId);
        var gainMult = SkillTuningStore.ResolveXpGainMultiplier(t, primaryTune);

        var primaryXp = t.SkillXpPrimaryFlat *
                        (1f + t.SkillXpPrimaryPercent / 100f) *
                        MathF.Max(0.05f, binding.Difficulty) *
                        MathF.Max(0.05f, difficultyScale) *
                        gainMult;

        if (primaryXp <= 0f)
        {
            return Array.Empty<SkillLevelUpEvent>();
        }

        SkillCatalog.EnsurePlayerSkills(character);
        var levelUps = new List<SkillLevelUpEvent>(2);
        levelUps.AddRange(GrantXpToSkill(character, binding.PrimarySkillId, primaryXp, t));

        var parentId = SkillCatalog.GetParentId(binding.PrimarySkillId);
        if (!string.IsNullOrWhiteSpace(parentId))
        {
            var parentTune = SkillTuningStore.Get(skillTuning, parentId);
            var parentGain = SkillTuningStore.ResolveXpGainMultiplier(t, parentTune);
            var parentXp = t.SkillXpParentFlat * parentGain +
                           primaryXp * (t.SkillXpParentPercent / 100f);
            if (parentXp > 0f)
            {
                levelUps.AddRange(GrantXpToSkill(character, parentId, parentXp, t));
            }
        }

        return levelUps;
    }

    /// <summary> True when XP was applied for a known action binding (level-ups optional). </summary>
    public static bool TryGrantActionXp(
        PlayerCharacter character,
        string actionKind,
        GameTuningOptions? tuning = null,
        float difficultyScale = 1f,
        IReadOnlyDictionary<string, SkillTuningEntry>? skillTuning = null)
    {
        if (SkillCatalog.GetActionBinding(actionKind) is null)
        {
            return false;
        }

        _ = GrantActionXp(character, actionKind, tuning, skillTuning, difficultyScale);
        return true;
    }

    public static ActionModifiers ResolveActionModifiers(
        PlayerCharacter character,
        string actionKind,
        GameTuningOptions? tuning = null,
        IReadOnlyDictionary<string, SkillTuningEntry>? skillTuning = null)
    {
        var t = (tuning ?? GameTuningOptions.Default).Sanitize();
        var binding = SkillCatalog.GetActionBinding(actionKind);
        if (binding is null)
        {
            return new ActionModifiers(1f, 1f, 1f, IsHardLocked: false);
        }

        var def = SkillCatalog.GetDefinition(binding.PrimarySkillId);
        if (def is null)
        {
            return new ActionModifiers(1f, 1f, 1f, IsHardLocked: false);
        }

        if (!IsSkillVisible(character, def))
        {
            return new ActionModifiers(1f, 1f, 1f, IsHardLocked: true);
        }

        var skillTune = SkillTuningStore.Get(skillTuning, def.Id);
        var level = GetSkillValue(character, def.Id);
        var softGate = SkillTuningStore.ResolveSoftGateLevel(def, skillTune);
        var softPenalty = SkillTuningStore.ResolveSoftGatePenalty(t, skillTune);
        var underSoftGate = level + 0.001f < softGate;

        float duration = 1f;
        float yield = 1f;
        float quality = 1f;

        var progress = Math.Clamp((level - 1f) / Math.Max(1f, t.SkillMaxLevel - 1f), 0f, 1f);
        var speedBonus = SkillTuningStore.ResolveSpeedBonus(t, skillTune);
        var yieldBonus = SkillTuningStore.ResolveYieldBonus(t, skillTune);
        var qualityBonus = SkillTuningStore.ResolveQualityBonus(t, skillTune);

        if (def.Effects.HasFlag(SkillEffectFlags.Speed))
        {
            duration = 1f / (1f + progress * speedBonus);
            if (underSoftGate)
            {
                duration *= softPenalty;
            }
        }
        else if (underSoftGate)
        {
            duration *= softPenalty;
        }

        if (def.Effects.HasFlag(SkillEffectFlags.Yield))
        {
            yield = 1f + progress * yieldBonus;
            if (underSoftGate)
            {
                yield = MathF.Max(0.25f, yield / softPenalty);
            }
        }

        if (def.Effects.HasFlag(SkillEffectFlags.Quality))
        {
            quality = 1f + progress * qualityBonus;
            if (underSoftGate)
            {
                quality = MathF.Max(0.25f, quality / softPenalty);
            }
        }

        return new ActionModifiers(
            DurationMultiplier: Math.Clamp(duration, 0.15f, 5f),
            YieldMultiplier: Math.Clamp(yield, 0.1f, 10f),
            QualityMultiplier: Math.Clamp(quality, 0.1f, 10f),
            IsHardLocked: false);
    }

    public static float ScaleDuration(
        PlayerCharacter character,
        string actionKind,
        float baseSeconds,
        GameTuningOptions? tuning = null,
        IReadOnlyDictionary<string, SkillTuningEntry>? skillTuning = null)
    {
        var mods = ResolveActionModifiers(character, actionKind, tuning, skillTuning);
        if (mods.IsHardLocked)
        {
            return baseSeconds;
        }

        return MathF.Max(0.05f, baseSeconds * mods.DurationMultiplier);
    }

    public static int ScaleYieldQuantity(
        PlayerCharacter character,
        string actionKind,
        int baseQuantity,
        GameTuningOptions? tuning = null,
        IReadOnlyDictionary<string, SkillTuningEntry>? skillTuning = null)
    {
        if (baseQuantity <= 0)
        {
            return 0;
        }

        var t = (tuning ?? GameTuningOptions.Default).Sanitize();
        var mods = ResolveActionModifiers(character, actionKind, tuning, skillTuning);
        if (mods.IsHardLocked)
        {
            return baseQuantity;
        }

        var scaled = baseQuantity * mods.YieldMultiplier * t.LootDropRateMultiplier;
        return Math.Max(1, (int)MathF.Round(scaled));
    }

    public static float ScaleQualityAmount(
        PlayerCharacter character,
        string actionKind,
        float baseAmount,
        GameTuningOptions? tuning = null,
        IReadOnlyDictionary<string, SkillTuningEntry>? skillTuning = null)
    {
        var mods = ResolveActionModifiers(character, actionKind, tuning, skillTuning);
        if (mods.IsHardLocked)
        {
            return baseAmount;
        }

        return MathF.Max(0.01f, baseAmount * mods.QualityMultiplier);
    }

    public static float ResolveActionCastSeconds(
        PlayerCharacter character,
        string actionKind,
        GameTuningOptions? tuning = null,
        IReadOnlyDictionary<string, SkillTuningEntry>? skillTuning = null,
        float? explicitCastSeconds = null)
    {
        var binding = SkillCatalog.GetActionBinding(actionKind);
        var skillTune = binding is null ? null : SkillTuningStore.Get(skillTuning, binding.PrimarySkillId);
        var baseSeconds = explicitCastSeconds is > 0.05f
            ? explicitCastSeconds.Value
            : SkillTuningStore.ResolveBaseCastSeconds(actionKind, skillTune);
        return ScaleDuration(character, actionKind, baseSeconds, tuning, skillTuning);
    }

    public static string? DestructionActionKindForTile(string? tileType)
    {
        var type = WorldTileTypes.Normalize(tileType);
        return type switch
        {
            WorldTileTypes.Tree => SkillActionKinds.FellTree,
            WorldTileTypes.Bush => SkillActionKinds.BreakBush,
            WorldTileTypes.Rock or WorldTileTypes.Boulder => SkillActionKinds.BreakRock,
            WorldTileTypes.WoodWall or WorldTileTypes.WoodFloor or WorldTileTypes.Railing or
            WorldTileTypes.StairsNorth or WorldTileTypes.StairsSouth or
            WorldTileTypes.StairsEast or WorldTileTypes.StairsWest => SkillActionKinds.FellTree,
            WorldTileTypes.StoneWall or WorldTileTypes.StoneFloor => SkillActionKinds.BreakRock,
            _ => null
        };
    }

    private static IReadOnlyList<SkillLevelUpEvent> GrantXpToSkill(
        PlayerCharacter character,
        string skillId,
        float xp,
        GameTuningOptions tuning)
    {
        if (xp <= 0f || SkillCatalog.GetDefinition(skillId) is null)
        {
            return Array.Empty<SkillLevelUpEvent>();
        }

        var def = SkillCatalog.GetDefinition(skillId)!;
        var row = SkillCatalog.GetOrCreate(character, skillId);
        if (row.Value >= tuning.SkillMaxLevel - 0.001f)
        {
            row.Value = tuning.SkillMaxLevel;
            row.Experience = 0f;
            row.UpdatedAt = DateTime.UtcNow;
            return Array.Empty<SkillLevelUpEvent>();
        }

        var levelBefore = MathF.Floor(row.Value);
        row.Experience += xp;
        row.UpdatedAt = DateTime.UtcNow;

        var levelUps = new List<SkillLevelUpEvent>(2);
        var guard = 0;
        while (row.Value < tuning.SkillMaxLevel - 0.001f && guard++ < 50)
        {
            var need = XpToNextLevel(row.Value, tuning);
            if (row.Experience + 0.0001f < need)
            {
                break;
            }

            row.Experience -= need;
            row.Value = MathF.Min(tuning.SkillMaxLevel, MathF.Floor(row.Value) + 1f);
            var whole = MathF.Floor(row.Value);
            if (whole > levelBefore)
            {
                levelUps.Add(new SkillLevelUpEvent(def.Id, def.Name, whole));
                levelBefore = whole;
            }
        }

        if (row.Value >= tuning.SkillMaxLevel - 0.001f)
        {
            row.Value = tuning.SkillMaxLevel;
            row.Experience = 0f;
            if (MathF.Floor(tuning.SkillMaxLevel) > levelBefore)
            {
                levelUps.Add(new SkillLevelUpEvent(def.Id, def.Name, tuning.SkillMaxLevel));
            }
        }

        return levelUps;
    }
}
