using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Derives effective STR/CON/DEX/Quickness, physical resists, and Sacred Artist combat scales
/// from cultivation stage (CoreDensity), path affinities (aspect mix), and skill contributions.
/// </summary>
public static class PlayerStatRules
{
    public const float BaselineAttribute = 10f;

    /// <summary>Points of attribute gained per 100 CoreDensity from stage alone.</summary>
    public const float AttributePerHundredDensity = 5f;

    /// <summary>How strongly path affinities nudge physical attributes (weight * this).</summary>
    public const float AffinityAttributeScale = 6f;

    /// <summary>How strongly path affinities nudge physical resists (weight * this).</summary>
    public const float AffinityResistScale = 4f;

    /// <summary>Melee damage: +1% per point of STR above baseline.</summary>
    public const float StrengthDamagePerPoint = 0.01f;

    /// <summary>Finesse weapons (slash/thrust): +0.6% per DEX above baseline.</summary>
    public const float DexterityWeaponPerPoint = 0.006f;

    /// <summary>Crush weapons lean on STR more: +0.4% extra per STR above baseline.</summary>
    public const float StrengthCrushExtraPerPoint = 0.004f;

    /// <summary>Weapon skill at 100 → +40% damage with that weapon family.</summary>
    public const float WeaponSkillDamageAtCap = 0.40f;

    /// <summary>Fighting skill at 100 → +20% all melee damage.</summary>
    public const float FightingSkillDamageAtCap = 0.20f;

    /// <summary>Physical resist points → mitigation (20 resist ≈ 8% mitigation).</summary>
    public const float ResistMitigationPerPoint = 0.004f;

    public const float MaxPhysicalResistMitigation = 0.35f;

    /// <summary>CON above baseline → MaxHealth (+0.8% per point).</summary>
    public const float ConstitutionHealthPerPoint = 0.008f;

    /// <summary>CON above baseline → passive HP regen (+1% per point).</summary>
    public const float ConstitutionRegenPerPoint = 0.01f;

    /// <summary>Quickness above baseline → move speed (+0.6% per point).</summary>
    public const float QuicknessMovePerPoint = 0.006f;

    public static PlayerStatSheet Resolve(PlayerCharacter character, GameTuningOptions? tuning = null)
    {
        ArgumentNullException.ThrowIfNull(character);
        var t = tuning ?? GameTuningOptions.Default;
        SkillCatalog.EnsurePlayerSkills(character);

        var core = character.EnsureActiveCore();
        var density = MathF.Max(0f, core.CoreDensity);
        var mix = CoreAspectMix.Parse(core.AspectCompositionJson, core.GetDominantAspect());

        var stageBase = BaselineAttribute + (density / 100f) * AttributePerHundredDensity;

        float str = stageBase;
        float con = stageBase;
        float dex = stageBase;
        float qui = stageBase;
        float rSlash = 0f;
        float rCrush = 0f;
        float rThrust = 0f;
        float madraRegen = 0f;
        float channelTough = 0f;
        float channelPower = 0f;
        float manaManip = 0f;

        // Path affinities (aspect mix) nudge attributes / resists.
        foreach (var (aspect, weight) in mix)
        {
            if (weight <= 0.001f)
            {
                continue;
            }

            var w = Math.Clamp(weight, 0f, 1f) * AffinityAttributeScale;
            var rw = Math.Clamp(weight, 0f, 1f) * AffinityResistScale;
            switch (AuraAspects.Normalize(aspect))
            {
                case AuraAspects.Force:
                    str += w * 1.15f;
                    rCrush += rw * 0.85f;
                    break;
                case AuraAspects.Sword:
                    dex += w * 0.90f;
                    str += w * 0.45f;
                    rSlash += rw;
                    break;
                case AuraAspects.Earth:
                    con += w * 1.20f;
                    str += w * 0.35f;
                    rCrush += rw * 1.10f;
                    break;
                case AuraAspects.Wind:
                    qui += w * 1.25f;
                    dex += w * 0.55f;
                    break;
                case AuraAspects.Water:
                    con += w * 0.55f;
                    qui += w * 0.40f;
                    rThrust += rw * 0.70f;
                    break;
                case AuraAspects.Fire:
                    str += w * 0.55f;
                    qui += w * 0.45f;
                    break;
                case AuraAspects.Life:
                    // Living-target / vitality bias — CON + soft thrust resist (flesh resilience).
                    con += w * 1.10f;
                    rThrust += rw * 0.55f;
                    break;
                case AuraAspects.Pure:
                    // Slight balanced nudge — Unsouled / Pure path pays less affinity tax.
                    str += w * 0.15f;
                    con += w * 0.15f;
                    dex += w * 0.15f;
                    qui += w * 0.15f;
                    break;
            }
        }

        // Skill contributions (data-driven).
        var maxLevel = MathF.Max(2f, t.SkillMaxLevel);
        foreach (var def in SkillCatalog.AllDefinitions)
        {
            var level = SkillRules.GetSkillValue(character, def.Id);
            foreach (var gain in SkillStatCatalog.GetGains(def.Id))
            {
                var amount = SkillStatCatalog.Contribution(level, gain.MaxAtLevelCap, maxLevel);
                switch (gain.AttributeId)
                {
                    case AttributeIds.Strength:
                        str += amount;
                        break;
                    case AttributeIds.Constitution:
                        con += amount;
                        break;
                    case AttributeIds.Dexterity:
                        dex += amount;
                        break;
                    case AttributeIds.Quickness:
                        qui += amount;
                        break;
                    case AttributeIds.ResistSlash:
                        rSlash += amount;
                        break;
                    case AttributeIds.ResistCrush:
                        rCrush += amount;
                        break;
                    case AttributeIds.ResistThrust:
                        rThrust += amount;
                        break;
                    case AttributeIds.MadraRegen:
                        madraRegen += amount;
                        break;
                    case AttributeIds.ChannelToughness:
                        channelTough += amount;
                        break;
                    case AttributeIds.ChannelingPower:
                        channelPower += amount;
                        break;
                    case AttributeIds.ManaManipulation:
                        manaManip += amount;
                        break;
                }
            }
        }

        return new PlayerStatSheet(
            Strength: Round1(str),
            Constitution: Round1(con),
            Dexterity: Round1(dex),
            Quickness: Round1(qui),
            ResistSlash: Round1(rSlash),
            ResistCrush: Round1(rCrush),
            ResistThrust: Round1(rThrust),
            MadraRegenBonus: Math.Clamp(madraRegen, 0f, 0.50f),
            ChannelToughnessBonus: Math.Clamp(channelTough, 0f, 0.35f),
            ChannelingPowerBonus: Math.Clamp(channelPower, 0f, 0.50f),
            ManaManipulationBonus: Math.Clamp(manaManip, 0f, 0.35f),
            AffinityWeights: mix);
    }

    public static float ResolveMaxHealth(PlayerCharacter character, GameTuningOptions? tuning = null)
    {
        var t = tuning ?? GameTuningOptions.Default;
        var stats = Resolve(character, t);
        var stageHp = CombatRules.GetStageMaxHealth(character.Stage, t.PlayerHealthMultiplier);
        var conFactor = 1f + (stats.Constitution - BaselineAttribute) * ConstitutionHealthPerPoint;
        return MathF.Max(1f, MathF.Round(stageHp * MathF.Max(0.50f, conFactor), 1));
    }

    public static float ResolveHealthRegenPerSecond(PlayerCharacter character, GameTuningOptions? tuning = null)
    {
        var t = tuning ?? GameTuningOptions.Default;
        var stats = Resolve(character, t);
        var factor = 1f + (stats.Constitution - BaselineAttribute) * ConstitutionRegenPerPoint;
        return MathF.Max(0f, t.PlayerHealthRegenPerSecond * MathF.Max(0.25f, factor));
    }

    public static float ResolveMoveSpeedMultiplier(PlayerStatSheet stats) =>
        Math.Clamp(1f + (stats.Quickness - BaselineAttribute) * QuicknessMovePerPoint, 0.70f, 1.85f);

    /// <summary>
    /// Outgoing melee / weapon power multiplier from STR, DEX, Fighting, and the matching weapon skill.
    /// </summary>
    public static float ResolveMeleePowerMultiplier(
        PlayerCharacter character,
        string? physicalDamageType,
        GameTuningOptions? tuning = null)
    {
        var t = tuning ?? GameTuningOptions.Default;
        var stats = Resolve(character, t);
        var strBonus = (stats.Strength - BaselineAttribute) * StrengthDamagePerPoint;
        var dexBonus = 0f;
        var crushExtra = 0f;
        var type = PhysicalDamageTypes.NormalizeOrNull(physicalDamageType);

        if (type is PhysicalDamageTypes.Slash or PhysicalDamageTypes.Thrust or PhysicalDamageTypes.Pierce)
        {
            dexBonus = (stats.Dexterity - BaselineAttribute) * DexterityWeaponPerPoint;
        }
        else if (type is PhysicalDamageTypes.Crush)
        {
            crushExtra = (stats.Strength - BaselineAttribute) * StrengthCrushExtraPerPoint;
        }

        var fightingProgress = SkillStatCatalog.SkillProgress(
            SkillRules.GetSkillValue(character, SkillCatalog.Ids.Fighting), t.SkillMaxLevel);
        var fightingBonus = fightingProgress * FightingSkillDamageAtCap;

        var weaponBonus = 0f;
        var weaponBinding = SkillStatCatalog.GetWeaponBinding(type);
        if (weaponBinding is not null)
        {
            var weaponProgress = SkillStatCatalog.SkillProgress(
                SkillRules.GetSkillValue(character, weaponBinding.SkillId), t.SkillMaxLevel);
            weaponBonus = weaponProgress * WeaponSkillDamageAtCap;
        }

        return Math.Clamp(1f + strBonus + dexBonus + crushExtra + fightingBonus + weaponBonus, 0.55f, 2.75f);
    }

    /// <summary>
    /// Technique / ability power multiplier from Channeling Power (+ small Mana Manipulation settle).
    /// </summary>
    public static float ResolveTechniquePowerMultiplier(PlayerStatSheet stats) =>
        Math.Clamp(1f + stats.ChannelingPowerBonus + stats.ManaManipulationBonus * 0.35f, 0.85f, 1.85f);

    /// <summary>
    /// Multiplier applied on top of core MadraRegenRate for passive regen ticks.
    /// Skill contribution is intentionally small — Wellspring / items / buffs stay dominant.
    /// </summary>
    public static float ResolveMadraRegenMultiplier(PlayerStatSheet stats) =>
        Math.Clamp(1f + stats.MadraRegenBonus, 0.85f, 1.75f);

    /// <summary>
    /// Multiplier on channel strain after character ChannelStrainMultiplier (lower = tougher channels).
    /// </summary>
    public static float ResolveChannelStrainSkillMultiplier(PlayerStatSheet stats) =>
        Math.Clamp(1f - stats.ChannelToughnessBonus, 0.55f, 1.05f);

    /// <summary>
    /// Soft Madra cost relief from Mana Manipulation (mirror-friendly — does not rewrite technique tables).
    /// </summary>
    public static float ResolveMadraCostSkillMultiplier(PlayerStatSheet stats) =>
        Math.Clamp(1f - stats.ManaManipulationBonus * 0.45f, 0.80f, 1.05f);

    public static float ResolvePhysicalResistMitigation(PlayerStatSheet stats, string? physicalDamageType)
    {
        var type = PhysicalDamageTypes.NormalizeOrNull(physicalDamageType);
        if (type is null)
        {
            return 0f;
        }

        var points = type switch
        {
            PhysicalDamageTypes.Slash => stats.ResistSlash,
            PhysicalDamageTypes.Crush => stats.ResistCrush,
            PhysicalDamageTypes.Thrust => stats.ResistThrust,
            // Pierce shares thrust resist for now (climb-first — dedicated pierce armor later).
            PhysicalDamageTypes.Pierce => stats.ResistThrust,
            _ => 0f
        };

        return Math.Clamp(MathF.Max(0f, points) * ResistMitigationPerPoint, 0f, MaxPhysicalResistMitigation);
    }

    public static float GetResistPoints(PlayerStatSheet stats, string? physicalDamageType) =>
        PhysicalDamageTypes.NormalizeOrNull(physicalDamageType) switch
        {
            PhysicalDamageTypes.Slash => stats.ResistSlash,
            PhysicalDamageTypes.Crush => stats.ResistCrush,
            PhysicalDamageTypes.Thrust => stats.ResistThrust,
            PhysicalDamageTypes.Pierce => stats.ResistThrust,
            _ => 0f
        };

    private static float Round1(float value) => MathF.Round(MathF.Max(0f, value), 1);
}
