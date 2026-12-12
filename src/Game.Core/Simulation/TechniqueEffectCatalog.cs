using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Data-driven Sacred Arts cast modifiers. Extend by adding rows / fields here — keep
/// <c>TryCastTechnique</c> as an executor of these specs, not a nest of aspect switches.
/// Blink / leap / world hazards can plug in as new fields later without rewriting callers.
/// </summary>
public sealed record EnforcerEffectSpec(
    float DurationSeconds,
    float MoveSpeedBonus,
    float StrikePowerBonus,
    float StrainReduction,
    float DamageMitigation,
    float CarryEncumbranceRelief,
    float HealPerSecond,
    float OverhealCapacity);

public sealed record LifeStrikeEffectSpec(
    float HealAmount,
    float OverhealFraction,
    float WitherDurationSeconds,
    float WitherMovePenalty,
    float WitherDamageTakenAmp,
    float BaseDamageScale);

/// <summary>Life Madra nurturing living flora (heal tile HP / mature saplings). Weak vs non-living by design.</summary>
public sealed record LifeGrowthEffectSpec(
    float FloraHealAmount,
    float AreaFloraHealAmount);

public static class TechniqueEffectCatalog
{
    public static EnforcerEffectSpec ResolveEnforcer(string aspect, string target, float power)
    {
        var p = MathF.Max(0.25f, power);
        var a = AuraAspects.Normalize(aspect);
        var t = string.IsNullOrWhiteSpace(target) ? EnforcerTargets.FullBody : target.Trim();

        if (string.Equals(t, EnforcerTargets.Legs, StringComparison.OrdinalIgnoreCase))
        {
            return a switch
            {
                AuraAspects.Fire => new(9f, 0.50f * p, 0f, 0.08f, 0f, 0f, 0f, 0f),
                AuraAspects.Water => new(14f, 0.36f * p, 0f, 0.10f, 0f, 0f, 0f, 0f),
                AuraAspects.Wind => new(12f, 0.48f * p, 0f, 0.08f, 0f, 0f, 0f, 0f),
                AuraAspects.Sword => new(11f, 0.40f * p, 0.05f * p, 0.08f, 0f, 0f, 0f, 0f),
                AuraAspects.Force => new(12f, 0.34f * p, 0.08f * p, 0.10f, 0f, 0.10f * p, 0f, 0f),
                _ => new(12f, 0.42f * p, 0f, 0.10f, 0f, 0f, 0f, 0f)
            };
        }

        if (string.Equals(t, EnforcerTargets.Arms, StringComparison.OrdinalIgnoreCase))
        {
            return a switch
            {
                AuraAspects.Sword => new(12f, 0.06f * p, 0.50f * p, 0.10f, 0f, 0f, 0f, 0f),
                AuraAspects.Force => new(12f, 0.08f * p, 0.48f * p, 0.10f, 0f, 0.05f * p, 0f, 0f),
                AuraAspects.Fire => new(11f, 0.08f * p, 0.42f * p, 0.08f, 0f, 0f, 0f, 0f),
                _ => new(12f, 0.08f * p, 0.45f * p, 0.10f, 0f, 0f, 0f, 0f)
            };
        }

        // FullBody
        return a switch
        {
            AuraAspects.Earth => new(
                DurationSeconds: 16f,
                MoveSpeedBonus: 0.08f * p,
                StrikePowerBonus: 0.10f * p,
                StrainReduction: Math.Clamp(0.28f * p, 0.18f, 0.42f),
                DamageMitigation: Math.Clamp(0.32f * p, 0.20f, 0.45f),
                CarryEncumbranceRelief: Math.Clamp(0.45f * p, 0.25f, 0.70f),
                HealPerSecond: 0f,
                OverhealCapacity: 0f),
            AuraAspects.Life => new(
                DurationSeconds: 14f,
                MoveSpeedBonus: 0.10f * p,
                StrikePowerBonus: 0.05f * p,
                StrainReduction: Math.Clamp(0.22f * p, 0.12f, 0.32f),
                DamageMitigation: Math.Clamp(0.12f * p, 0.08f, 0.22f),
                CarryEncumbranceRelief: 0f,
                HealPerSecond: 4.5f * p,
                OverhealCapacity: 25f * p),
            AuraAspects.Pure => new(
                DurationSeconds: 14f,
                MoveSpeedBonus: 0.18f * p,
                StrikePowerBonus: 0.12f * p,
                StrainReduction: Math.Clamp(0.35f * p, 0.20f, 0.50f),
                DamageMitigation: Math.Clamp(0.18f * p, 0.12f, 0.28f),
                CarryEncumbranceRelief: 0f,
                HealPerSecond: 0f,
                OverhealCapacity: 0f),
            _ => new(
                DurationSeconds: 14f,
                MoveSpeedBonus: 0.18f * p,
                StrikePowerBonus: 0.16f * p,
                StrainReduction: Math.Clamp(0.35f * p, 0.20f, 0.50f),
                DamageMitigation: Math.Clamp(0.22f * p, 0.15f, 0.35f),
                CarryEncumbranceRelief: 0f,
                HealPerSecond: 0f,
                OverhealCapacity: 0f)
        };
    }

    public static LifeStrikeEffectSpec ResolveLifeStrike(float power)
    {
        var p = MathF.Max(0.25f, power);
        return new LifeStrikeEffectSpec(
            HealAmount: 18f * p,
            OverhealFraction: 0.55f,
            WitherDurationSeconds: 8f,
            WitherMovePenalty: 0.22f * p,
            WitherDamageTakenAmp: 0.18f * p,
            BaseDamageScale: 0.35f);
    }

    public static LifeGrowthEffectSpec ResolveLifeGrowth(float power)
    {
        var p = MathF.Max(0.25f, power);
        return new LifeGrowthEffectSpec(
            FloraHealAmount: 28f * p,
            AreaFloraHealAmount: 12f * p);
    }

    public static bool IsPhantomHandsForger(string aspect, string forgerShape) =>
        string.Equals(AuraAspects.Normalize(aspect), AuraAspects.Force, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(forgerShape, ForgerShapes.Orb, StringComparison.OrdinalIgnoreCase);

    public static bool CreatesCondensedStone(string aspect, string forgerShape) =>
        string.Equals(AuraAspects.Normalize(aspect), AuraAspects.Earth, StringComparison.OrdinalIgnoreCase) &&
        (string.Equals(forgerShape, ForgerShapes.Shield, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(forgerShape, ForgerShapes.Orb, StringComparison.OrdinalIgnoreCase));

    public static int CondensedStoneQuantity(string forgerShape, float power) =>
        string.Equals(forgerShape, ForgerShapes.Shield, StringComparison.OrdinalIgnoreCase)
            ? Math.Clamp((int)MathF.Round(2f * power), 1, 4)
            : Math.Clamp((int)MathF.Round(1f * power), 1, 2);

    public const float PhantomHandsDurationSeconds = 180f;
}
