using System.Globalization;

namespace Game.Core.Simulation;

/// <summary>
/// Authoritative, SQL-backed live server tuning parameters persisted in <c>dbo.ServerConfigs</c>
/// under <c>Tuning:*</c> keys and editable live from the Admin Console without restarting the server.
/// </summary>
public sealed record GameTuningOptions
{
    public const string KeyPrefix = "Tuning:";

    public static readonly GameTuningOptions Default = new();

    // --- Health & World Durability ---

    /// <summary>Scales player MaxHealth across all cultivation stages (1.0 = Foundation 100, Copper 140, Iron 200, Jade 280).</summary>
    public float PlayerHealthMultiplier { get; init; } = 1.0f;

    /// <summary>Out-of-combat passive player HP regenerated per second.</summary>
    public float PlayerHealthRegenPerSecond { get; init; } = 0.5f;

    /// <summary>Seconds before a knocked-out player respawns at origin with full HP.</summary>
    public float PlayerRespawnDelaySeconds { get; init; } = 3.5f;

    /// <summary>Terrain vertex durability HP before cratering downward by -0.25 Z.</summary>
    public float GroundHealth { get; init; } = 300f;

    /// <summary>Scales structural HP of walls, floors, stairs, and railings (1.0 = StoneWall 400, WoodWall 180).</summary>
    public float WallHealthMultiplier { get; init; } = 1.0f;

    // --- Combat & Core-Density Damage Scaling ---

    /// <summary>Global multiplier on all Striker, Forger, and Ruler ability damage.</summary>
    public float AbilityDamageMultiplier { get; init; } = 1.0f;

    /// <summary>
    /// Exponent applied to core density rating for ability damage:
    /// 2.4 = steep Cradle tier gap (~5.7x Jade vs Copper), 1.0 = linear.
    /// </summary>
    public float DensityDamageExponent { get; init; } = 2.4f;

    /// <summary>
    /// Linear rating increase per 100 CoreDensity (per advancement stage) before exponentiation (default 0.80).
    /// </summary>
    public float DensityStepPerStage { get; init; } = 0.80f;

    /// <summary>
    /// Scales how strong elemental weaknesses and resistances are (0.0 = neutral, 1.0 = standard, 2.0 = extreme).
    /// </summary>
    public float WeaknessMultiplierScale { get; init; } = 1.0f;

    // --- Cultivation, Channels & Madra ---

    /// <summary>Global multiplier on Channel Strain gained from cycling, focusing, casting, weaving, and switching cores.</summary>
    public float StrainMultiplier { get; init; } = 1.0f;

    /// <summary>Global multiplier on Channel Strain recovery rate while idle or burned.</summary>
    public float ChannelRecoveryMultiplier { get; init; } = 1.0f;

    /// <summary>Duration (seconds) of Channel Burn lockout when strain hits 100%.</summary>
    public float BurnLockoutSeconds { get; init; } = 10.0f;

    /// <summary>Global multiplier on passive core Madra trickle regeneration.</summary>
    public float PassiveMadraRegenMultiplier { get; init; } = 1.0f;

    /// <summary>Global multiplier on Cycling Madra intake and ambient Vital Aura draw speed.</summary>
    public float CyclingIntakeMultiplier { get; init; } = 1.0f;

    /// <summary>Global multiplier on Core Density compression speed while Focusing.</summary>
    public float FocusSpeedMultiplier { get; init; } = 1.0f;

    /// <summary>Global multiplier on MadraMax core capacity expansion (overcharge, negative deficit, internal cycling).</summary>
    public float MadraCapExpansionMultiplier { get; init; } = 1.0f;

    /// <summary>Maximum allowed MadraMax per core.</summary>
    public float MaxCoreCapacityCap { get; init; } = 500f;

    /// <summary>Global multiplier on core affinity shifting and purification speed.</summary>
    public float AffinityShiftSpeedMultiplier { get; init; } = 1.0f;

    // --- World & Game Feel ---

    /// <summary>Global multiplier on player movement speed.</summary>
    public float MoveSpeedMultiplier { get; init; } = 1.0f;

    /// <summary>Global multiplier on skill cast cooldowns (lower = faster casting).</summary>
    public float SkillCooldownMultiplier { get; init; } = 1.0f;

    /// <summary>Global multiplier on technique Madra cast costs.</summary>
    public float SkillMadraCostMultiplier { get; init; } = 1.0f;

    /// <summary>Global multiplier on ambient Vital Aura source regeneration speed.</summary>
    public float AuraRegenMultiplier { get; init; } = 1.0f;

    // --- Trade Skills & Loot ---

    /// <summary>Global multiplier on all trade-skill XP gains.</summary>
    public float SkillXpGainMultiplier { get; init; } = 1.0f;

    /// <summary>Flat XP granted to the primary skill for a tagged action (before percent / difficulty).</summary>
    public float SkillXpPrimaryFlat { get; init; } = 4.0f;

    /// <summary>Extra percent of primary flat XP (100 = double the flat portion).</summary>
    public float SkillXpPrimaryPercent { get; init; } = 0f;

    /// <summary>Flat XP granted to the parent skill when a child action succeeds.</summary>
    public float SkillXpParentFlat { get; init; } = 0.5f;

    /// <summary>Percent of primary XP also granted to the parent skill (25 = +25% of primary).</summary>
    public float SkillXpParentPercent { get; init; } = 25f;

    /// <summary>Base XP required to advance from level 1 → 2 (scales by SkillXpCurveExponent).</summary>
    public float SkillXpCurveBase { get; init; } = 20f;

    /// <summary>Exponent on skill level for XP-to-next (Wurm-like diminishing returns as you climb).</summary>
    public float SkillXpCurveExponent { get; init; } = 1.35f;

    /// <summary>Maximum trade skill level.</summary>
    public float SkillMaxLevel { get; init; } = 100f;

    /// <summary>At max skill, Speed actions complete this much faster (0.5 = ~33% shorter with 1/(1+0.5)).</summary>
    public float SkillSpeedBonusAtCap { get; init; } = 0.5f;

    /// <summary>At max skill, Yield actions multiply drop quantity by (1 + this).</summary>
    public float SkillYieldBonusAtCap { get; init; } = 0.5f;

    /// <summary>At max skill, Quality actions multiply repair/build quality by (1 + this).</summary>
    public float SkillQualityBonusAtCap { get; init; } = 0.35f;

    /// <summary>Duration/yield/quality soft-gate penalty when under a skill's SoftGateLevel (&gt;1 = slower / worse).</summary>
    public float SkillSoftGatePenalty { get; init; } = 1.35f;

    /// <summary>Global multiplier on destruction/salvage loot quantities (stacks with skill Yield).</summary>
    public float LootDropRateMultiplier { get; init; } = 1.0f;

    /// <summary>
    /// Returns a sanitized copy with every tuning knob clamped into safe simulation bounds.
    /// </summary>
    public GameTuningOptions Sanitize() => new()
    {
        PlayerHealthMultiplier = ClampFinite(PlayerHealthMultiplier, 0.05f, 100f, Default.PlayerHealthMultiplier),
        PlayerHealthRegenPerSecond = ClampFinite(PlayerHealthRegenPerSecond, 0f, 500f, Default.PlayerHealthRegenPerSecond),
        PlayerRespawnDelaySeconds = ClampFinite(PlayerRespawnDelaySeconds, 0.1f, 60f, Default.PlayerRespawnDelaySeconds),
        GroundHealth = ClampFinite(GroundHealth, 1f, 50000f, Default.GroundHealth),
        WallHealthMultiplier = ClampFinite(WallHealthMultiplier, 0.05f, 100f, Default.WallHealthMultiplier),

        AbilityDamageMultiplier = ClampFinite(AbilityDamageMultiplier, 0.01f, 100f, Default.AbilityDamageMultiplier),
        DensityDamageExponent = ClampFinite(DensityDamageExponent, 0.1f, 6.0f, Default.DensityDamageExponent),
        DensityStepPerStage = ClampFinite(DensityStepPerStage, 0.05f, 5.0f, Default.DensityStepPerStage),
        WeaknessMultiplierScale = ClampFinite(WeaknessMultiplierScale, 0f, 5.0f, Default.WeaknessMultiplierScale),

        StrainMultiplier = ClampFinite(StrainMultiplier, 0f, 25f, Default.StrainMultiplier),
        ChannelRecoveryMultiplier = ClampFinite(ChannelRecoveryMultiplier, 0.05f, 50f, Default.ChannelRecoveryMultiplier),
        BurnLockoutSeconds = ClampFinite(BurnLockoutSeconds, 0.1f, 60f, Default.BurnLockoutSeconds),
        PassiveMadraRegenMultiplier = ClampFinite(PassiveMadraRegenMultiplier, 0f, 100f, Default.PassiveMadraRegenMultiplier),
        CyclingIntakeMultiplier = ClampFinite(CyclingIntakeMultiplier, 0.01f, 100f, Default.CyclingIntakeMultiplier),
        FocusSpeedMultiplier = ClampFinite(FocusSpeedMultiplier, 0.01f, 100f, Default.FocusSpeedMultiplier),
        MadraCapExpansionMultiplier = ClampFinite(MadraCapExpansionMultiplier, 0f, 100f, Default.MadraCapExpansionMultiplier),
        MaxCoreCapacityCap = ClampFinite(MaxCoreCapacityCap, 50f, 50000f, Default.MaxCoreCapacityCap),
        AffinityShiftSpeedMultiplier = ClampFinite(AffinityShiftSpeedMultiplier, 0.01f, 100f, Default.AffinityShiftSpeedMultiplier),

        MoveSpeedMultiplier = ClampFinite(MoveSpeedMultiplier, 0.1f, 10f, Default.MoveSpeedMultiplier),
        SkillCooldownMultiplier = ClampFinite(SkillCooldownMultiplier, 0.05f, 10f, Default.SkillCooldownMultiplier),
        SkillMadraCostMultiplier = ClampFinite(SkillMadraCostMultiplier, 0f, 10f, Default.SkillMadraCostMultiplier),
        AuraRegenMultiplier = ClampFinite(AuraRegenMultiplier, 0f, 100f, Default.AuraRegenMultiplier),

        SkillXpGainMultiplier = ClampFinite(SkillXpGainMultiplier, 0f, 100f, Default.SkillXpGainMultiplier),
        SkillXpPrimaryFlat = ClampFinite(SkillXpPrimaryFlat, 0f, 1000f, Default.SkillXpPrimaryFlat),
        SkillXpPrimaryPercent = ClampFinite(SkillXpPrimaryPercent, 0f, 1000f, Default.SkillXpPrimaryPercent),
        SkillXpParentFlat = ClampFinite(SkillXpParentFlat, 0f, 1000f, Default.SkillXpParentFlat),
        SkillXpParentPercent = ClampFinite(SkillXpParentPercent, 0f, 1000f, Default.SkillXpParentPercent),
        SkillXpCurveBase = ClampFinite(SkillXpCurveBase, 1f, 10000f, Default.SkillXpCurveBase),
        SkillXpCurveExponent = ClampFinite(SkillXpCurveExponent, 0.5f, 4f, Default.SkillXpCurveExponent),
        SkillMaxLevel = ClampFinite(SkillMaxLevel, 10f, 200f, Default.SkillMaxLevel),
        SkillSpeedBonusAtCap = ClampFinite(SkillSpeedBonusAtCap, 0f, 5f, Default.SkillSpeedBonusAtCap),
        SkillYieldBonusAtCap = ClampFinite(SkillYieldBonusAtCap, 0f, 5f, Default.SkillYieldBonusAtCap),
        SkillQualityBonusAtCap = ClampFinite(SkillQualityBonusAtCap, 0f, 5f, Default.SkillQualityBonusAtCap),
        SkillSoftGatePenalty = ClampFinite(SkillSoftGatePenalty, 1f, 5f, Default.SkillSoftGatePenalty),
        LootDropRateMultiplier = ClampFinite(LootDropRateMultiplier, 0f, 50f, Default.LootDropRateMultiplier)
    };

    /// <summary>
    /// Serializes all tuning values into <c>dbo.ServerConfigs</c> key/value entries.
    /// </summary>
    public Dictionary<string, string> ToConfigDictionary()
    {
        var s = Sanitize();
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [KeyPrefix + nameof(PlayerHealthMultiplier)] = Format(s.PlayerHealthMultiplier),
            [KeyPrefix + nameof(PlayerHealthRegenPerSecond)] = Format(s.PlayerHealthRegenPerSecond),
            [KeyPrefix + nameof(PlayerRespawnDelaySeconds)] = Format(s.PlayerRespawnDelaySeconds),
            [KeyPrefix + nameof(GroundHealth)] = Format(s.GroundHealth),
            [KeyPrefix + nameof(WallHealthMultiplier)] = Format(s.WallHealthMultiplier),

            [KeyPrefix + nameof(AbilityDamageMultiplier)] = Format(s.AbilityDamageMultiplier),
            [KeyPrefix + nameof(DensityDamageExponent)] = Format(s.DensityDamageExponent),
            [KeyPrefix + nameof(DensityStepPerStage)] = Format(s.DensityStepPerStage),
            [KeyPrefix + nameof(WeaknessMultiplierScale)] = Format(s.WeaknessMultiplierScale),

            [KeyPrefix + nameof(StrainMultiplier)] = Format(s.StrainMultiplier),
            [KeyPrefix + nameof(ChannelRecoveryMultiplier)] = Format(s.ChannelRecoveryMultiplier),
            [KeyPrefix + nameof(BurnLockoutSeconds)] = Format(s.BurnLockoutSeconds),
            [KeyPrefix + nameof(PassiveMadraRegenMultiplier)] = Format(s.PassiveMadraRegenMultiplier),
            [KeyPrefix + nameof(CyclingIntakeMultiplier)] = Format(s.CyclingIntakeMultiplier),
            [KeyPrefix + nameof(FocusSpeedMultiplier)] = Format(s.FocusSpeedMultiplier),
            [KeyPrefix + nameof(MadraCapExpansionMultiplier)] = Format(s.MadraCapExpansionMultiplier),
            [KeyPrefix + nameof(MaxCoreCapacityCap)] = Format(s.MaxCoreCapacityCap),
            [KeyPrefix + nameof(AffinityShiftSpeedMultiplier)] = Format(s.AffinityShiftSpeedMultiplier),

            [KeyPrefix + nameof(MoveSpeedMultiplier)] = Format(s.MoveSpeedMultiplier),
            [KeyPrefix + nameof(SkillCooldownMultiplier)] = Format(s.SkillCooldownMultiplier),
            [KeyPrefix + nameof(SkillMadraCostMultiplier)] = Format(s.SkillMadraCostMultiplier),
            [KeyPrefix + nameof(AuraRegenMultiplier)] = Format(s.AuraRegenMultiplier),

            [KeyPrefix + nameof(SkillXpGainMultiplier)] = Format(s.SkillXpGainMultiplier),
            [KeyPrefix + nameof(SkillXpPrimaryFlat)] = Format(s.SkillXpPrimaryFlat),
            [KeyPrefix + nameof(SkillXpPrimaryPercent)] = Format(s.SkillXpPrimaryPercent),
            [KeyPrefix + nameof(SkillXpParentFlat)] = Format(s.SkillXpParentFlat),
            [KeyPrefix + nameof(SkillXpParentPercent)] = Format(s.SkillXpParentPercent),
            [KeyPrefix + nameof(SkillXpCurveBase)] = Format(s.SkillXpCurveBase),
            [KeyPrefix + nameof(SkillXpCurveExponent)] = Format(s.SkillXpCurveExponent),
            [KeyPrefix + nameof(SkillMaxLevel)] = Format(s.SkillMaxLevel),
            [KeyPrefix + nameof(SkillSpeedBonusAtCap)] = Format(s.SkillSpeedBonusAtCap),
            [KeyPrefix + nameof(SkillYieldBonusAtCap)] = Format(s.SkillYieldBonusAtCap),
            [KeyPrefix + nameof(SkillQualityBonusAtCap)] = Format(s.SkillQualityBonusAtCap),
            [KeyPrefix + nameof(SkillSoftGatePenalty)] = Format(s.SkillSoftGatePenalty),
            [KeyPrefix + nameof(LootDropRateMultiplier)] = Format(s.LootDropRateMultiplier)
        };
    }

    /// <summary>
    /// Hydrates tuning options from <c>dbo.ServerConfigs</c>, falling back to defaults for any missing keys.
    /// </summary>
    public static GameTuningOptions FromConfigDictionary(IReadOnlyDictionary<string, string>? configs)
    {
        if (configs is null || configs.Count == 0)
        {
            return Default;
        }

        return new GameTuningOptions
        {
            PlayerHealthMultiplier = ReadFloat(configs, nameof(PlayerHealthMultiplier), Default.PlayerHealthMultiplier),
            PlayerHealthRegenPerSecond = ReadFloat(configs, nameof(PlayerHealthRegenPerSecond), Default.PlayerHealthRegenPerSecond),
            PlayerRespawnDelaySeconds = ReadFloat(configs, nameof(PlayerRespawnDelaySeconds), Default.PlayerRespawnDelaySeconds),
            GroundHealth = ReadFloat(configs, nameof(GroundHealth), Default.GroundHealth),
            WallHealthMultiplier = ReadFloat(configs, nameof(WallHealthMultiplier), Default.WallHealthMultiplier),

            AbilityDamageMultiplier = ReadFloat(configs, nameof(AbilityDamageMultiplier), Default.AbilityDamageMultiplier),
            DensityDamageExponent = ReadFloat(configs, nameof(DensityDamageExponent), Default.DensityDamageExponent),
            DensityStepPerStage = ReadFloat(configs, nameof(DensityStepPerStage), Default.DensityStepPerStage),
            WeaknessMultiplierScale = ReadFloat(configs, nameof(WeaknessMultiplierScale), Default.WeaknessMultiplierScale),

            StrainMultiplier = ReadFloat(configs, nameof(StrainMultiplier), Default.StrainMultiplier),
            ChannelRecoveryMultiplier = ReadFloat(configs, nameof(ChannelRecoveryMultiplier), Default.ChannelRecoveryMultiplier),
            BurnLockoutSeconds = ReadFloat(configs, nameof(BurnLockoutSeconds), Default.BurnLockoutSeconds),
            PassiveMadraRegenMultiplier = ReadFloat(configs, nameof(PassiveMadraRegenMultiplier), Default.PassiveMadraRegenMultiplier),
            CyclingIntakeMultiplier = ReadFloat(configs, nameof(CyclingIntakeMultiplier), Default.CyclingIntakeMultiplier),
            FocusSpeedMultiplier = ReadFloat(configs, nameof(FocusSpeedMultiplier), Default.FocusSpeedMultiplier),
            MadraCapExpansionMultiplier = ReadFloat(configs, nameof(MadraCapExpansionMultiplier), Default.MadraCapExpansionMultiplier),
            MaxCoreCapacityCap = ReadFloat(configs, nameof(MaxCoreCapacityCap), Default.MaxCoreCapacityCap),
            AffinityShiftSpeedMultiplier = ReadFloat(configs, nameof(AffinityShiftSpeedMultiplier), Default.AffinityShiftSpeedMultiplier),

            MoveSpeedMultiplier = ReadFloat(configs, nameof(MoveSpeedMultiplier), Default.MoveSpeedMultiplier),
            SkillCooldownMultiplier = ReadFloat(configs, nameof(SkillCooldownMultiplier), Default.SkillCooldownMultiplier),
            SkillMadraCostMultiplier = ReadFloat(configs, nameof(SkillMadraCostMultiplier), Default.SkillMadraCostMultiplier),
            AuraRegenMultiplier = ReadFloat(configs, nameof(AuraRegenMultiplier), Default.AuraRegenMultiplier),

            SkillXpGainMultiplier = ReadFloat(configs, nameof(SkillXpGainMultiplier), Default.SkillXpGainMultiplier),
            SkillXpPrimaryFlat = ReadFloat(configs, nameof(SkillXpPrimaryFlat), Default.SkillXpPrimaryFlat),
            SkillXpPrimaryPercent = ReadFloat(configs, nameof(SkillXpPrimaryPercent), Default.SkillXpPrimaryPercent),
            SkillXpParentFlat = ReadFloat(configs, nameof(SkillXpParentFlat), Default.SkillXpParentFlat),
            SkillXpParentPercent = ReadFloat(configs, nameof(SkillXpParentPercent), Default.SkillXpParentPercent),
            SkillXpCurveBase = ReadFloat(configs, nameof(SkillXpCurveBase), Default.SkillXpCurveBase),
            SkillXpCurveExponent = ReadFloat(configs, nameof(SkillXpCurveExponent), Default.SkillXpCurveExponent),
            SkillMaxLevel = ReadFloat(configs, nameof(SkillMaxLevel), Default.SkillMaxLevel),
            SkillSpeedBonusAtCap = ReadFloat(configs, nameof(SkillSpeedBonusAtCap), Default.SkillSpeedBonusAtCap),
            SkillYieldBonusAtCap = ReadFloat(configs, nameof(SkillYieldBonusAtCap), Default.SkillYieldBonusAtCap),
            SkillQualityBonusAtCap = ReadFloat(configs, nameof(SkillQualityBonusAtCap), Default.SkillQualityBonusAtCap),
            SkillSoftGatePenalty = ReadFloat(configs, nameof(SkillSoftGatePenalty), Default.SkillSoftGatePenalty),
            LootDropRateMultiplier = ReadFloat(configs, nameof(LootDropRateMultiplier), Default.LootDropRateMultiplier)
        }.Sanitize();
    }

    private static float ClampFinite(float value, float min, float max, float fallback) =>
        float.IsNaN(value) || float.IsInfinity(value) ? fallback : Math.Clamp(value, min, max);

    private static string Format(float value) =>
        MathF.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture);

    private static float ReadFloat(IReadOnlyDictionary<string, string> configs, string propertyName, float fallback)
    {
        if (configs.TryGetValue(KeyPrefix + propertyName, out var raw) &&
            float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) &&
            !float.IsNaN(parsed) &&
            !float.IsInfinity(parsed))
        {
            return parsed;
        }

        return fallback;
    }
}
