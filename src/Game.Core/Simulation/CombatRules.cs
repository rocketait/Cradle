using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Target material/armor categories used to resolve elemental weaknesses and resistances.
/// </summary>
public enum DamageTargetMaterial
{
    Player,
    Wood,
    Stone,
    Terrain
}

/// <summary>
/// Pure, deterministic Sacred Arts combat damage calculator:
/// scales skill damage continuously from the caster's <see cref="CoreDensityScale"/> rating
/// (Copper hits much harder than Foundation, Iron harder than Copper, etc.) and applies
/// elemental weakness/resistance multipliers against wood, stone, terrain, and opposing-aspect players.
/// </summary>
public static class CombatRules
{
    public const float BasePlayerMaxHealth = 100f;
    public const float PlayerPassiveHealthRegenPerSecond = 0.5f;
    public const float PlayerRespawnDelaySeconds = 3.5f;
    public const float DefaultTerrainVertexMaxHealth = 300f;

    public static float GetStageMaxHealth(string? stage, float playerHealthMultiplier = 1.0f)
    {
        var baseHp = stage?.Trim() switch
        {
            "Copper" => 140f,
            "Iron" => 200f,
            "Jade" => 280f,
            "Lowgold" => 380f,
            "Highgold" => 500f,
            "Truegold" => 650f,
            _ => BasePlayerMaxHealth
        };
        return MathF.Max(1f, MathF.Round(baseHp * MathF.Max(0.05f, playerHealthMultiplier), 1));
    }

    public static DamageTargetMaterial GetTileMaterial(string tileType) => tileType switch
    {
        WorldTileTypes.StoneWall or WorldTileTypes.StoneFloor or
        WorldTileTypes.Rock or WorldTileTypes.Boulder => DamageTargetMaterial.Stone,
        WorldTileTypes.WoodWall or WorldTileTypes.WoodFloor or WorldTileTypes.Railing or
        WorldTileTypes.StairsNorth or WorldTileTypes.StairsSouth or
        WorldTileTypes.StairsEast or WorldTileTypes.StairsWest or
        WorldTileTypes.HitchPost or
        WorldTileTypes.Tree or WorldTileTypes.Bush or WorldTileTypes.Sapling or
        WorldTileTypes.Herb or WorldTileTypes.Flower or WorldTileTypes.Vine or
        WorldTileTypes.Thornvine or WorldTileTypes.GrainCrop or
        WorldTileTypes.AuraTree or WorldTileTypes.SacredAuraTree or
        WorldTileTypes.FireBloom or WorldTileTypes.WaterLotus or WorldTileTypes.WindReed or
        WorldTileTypes.EarthMoss or WorldTileTypes.SwordBramble => DamageTargetMaterial.Wood,
        _ => DamageTargetMaterial.Terrain
    };

    /// <summary>
    /// Resolves the elemental weakness/resistance multiplier for an attack of <paramref name="attackAspect"/>
    /// hitting a target of <paramref name="material"/> (with optional <paramref name="defenderCoreAspect"/> for players).
    /// </summary>
    public static (float Multiplier, string EffectivenessTag) EvaluateElementalMultiplier(
        string attackAspect,
        DamageTargetMaterial material,
        string? defenderCoreAspect = null,
        float weaknessMultiplierScale = 1.0f)
    {
        var aspect = AuraAspects.Normalize(attackAspect);

        float rawMult = material switch
        {
            DamageTargetMaterial.Wood => aspect switch
            {
                AuraAspects.Fire => 2.20f,
                AuraAspects.Sword => 1.45f,
                AuraAspects.Force => 1.25f,
                AuraAspects.Water => 0.65f,
                // Life Madra struggles against non-living matter.
                AuraAspects.Life => 0.35f,
                _ => 1.0f
            },
            DamageTargetMaterial.Stone => aspect switch
            {
                AuraAspects.Earth => 1.85f,
                AuraAspects.Force => 1.65f,
                AuraAspects.Sword => 0.75f,
                AuraAspects.Fire => 0.65f,
                AuraAspects.Wind => 0.75f,
                AuraAspects.Life => 0.25f,
                _ => 1.0f
            },
            DamageTargetMaterial.Terrain => aspect switch
            {
                AuraAspects.Earth => 2.40f,
                AuraAspects.Force => 1.75f,
                AuraAspects.Water => 1.35f,
                AuraAspects.Fire => 0.55f,
                AuraAspects.Wind => 0.55f,
                AuraAspects.Sword => 0.60f,
                AuraAspects.Life => 0.30f,
                _ => 1.0f
            },
            DamageTargetMaterial.Player => EvaluatePlayerAspectMultiplier(aspect, defenderCoreAspect),
            _ => 1.0f
        };

        var scale = Math.Clamp(weaknessMultiplierScale, 0f, 5f);
        var mult = Math.Clamp(1f + (rawMult - 1f) * scale, 0.15f, 6.0f);
        var tag = mult >= 1.30f ? "WEAK!" : mult <= 0.78f ? "RESIST" : string.Empty;
        return (mult, tag);
    }

    private static float EvaluatePlayerAspectMultiplier(string attackAspect, string? defenderCoreAspect)
    {
        if (string.Equals(attackAspect, AuraAspects.Pure, StringComparison.OrdinalIgnoreCase))
        {
            // Pure Madra disrupts spirit channels cleanly without elemental resistance.
            return 1.15f;
        }

        // Life can still nick living targets, but it is intentionally soft — primary tools are heal / wither.
        if (string.Equals(attackAspect, AuraAspects.Life, StringComparison.OrdinalIgnoreCase))
        {
            return 0.55f;
        }

        if (string.IsNullOrWhiteSpace(defenderCoreAspect))
        {
            return 1.0f;
        }

        var def = AuraAspects.Normalize(defenderCoreAspect);
        if (string.Equals(attackAspect, def, StringComparison.OrdinalIgnoreCase))
        {
            return 0.75f;
        }

        if (AuraAspects.AreOpposites(attackAspect, def))
        {
            return 1.35f;
        }

        return 1.0f;
    }

    /// <summary>
    /// Computes the core-density damage multiplier from continuous <paramref name="casterCoreDensity"/>
    /// using <see cref="GameTuningOptions.DensityStepPerStage"/> and <see cref="GameTuningOptions.DensityDamageExponent"/>.
    /// Raising the exponent widens the gap between stages (e.g., Jade dealing 4x–10x Copper damage).
    /// </summary>
    public static float ComputeDensityDamageMultiplier(float casterCoreDensity, GameTuningOptions? tuning = null)
    {
        var t = tuning ?? GameTuningOptions.Default;
        var rating = 0.60f + (MathF.Max(0f, casterCoreDensity) / 100f) * t.DensityStepPerStage;
        return MathF.Pow(MathF.Max(0.1f, rating), t.DensityDamageExponent);
    }

    /// <summary>
    /// Computes final damage scaled continuously by the caster's CoreDensity rating and live <see cref="GameTuningOptions"/>.
    /// Optional <paramref name="physicalDamageType"/> applies slash/crush/thrust resist mitigation for player targets.
    /// </summary>
    public static (float Damage, string EffectivenessTag) ComputeDamage(
        float baseDamage,
        float casterCoreDensity,
        float powerMultiplier,
        float aspectPotency,
        string attackAspect,
        DamageTargetMaterial material,
        string? defenderCoreAspect = null,
        float defenderMitigation = 0f,
        GameTuningOptions? tuning = null,
        string? physicalDamageType = null,
        float physicalResistMitigation = 0f)
    {
        var t = tuning ?? GameTuningOptions.Default;
        var densityFactor = ComputeDensityDamageMultiplier(casterCoreDensity, t);
        var (elemMult, tag) = EvaluateElementalMultiplier(attackAspect, material, defenderCoreAspect, t.WeaknessMultiplierScale);

        var totalMitigation = defenderMitigation;
        if (material == DamageTargetMaterial.Player &&
            PhysicalDamageTypes.IsValid(physicalDamageType) &&
            physicalResistMitigation > 0f)
        {
            totalMitigation += Math.Clamp(physicalResistMitigation, 0f, PlayerStatRules.MaxPhysicalResistMitigation);
        }

        // defenderMitigation may be negative (Wither / overheal fragility) to amplify damage up to 1.45x.
        var mitigation = Math.Clamp(1f - totalMitigation, 0.25f, 1.45f);
        var raw = baseDamage * t.AbilityDamageMultiplier * densityFactor * MathF.Max(0.25f, powerMultiplier) * Math.Clamp(aspectPotency, 0.25f, 1.5f) * elemMult * mitigation;

        var physTag = string.Empty;
        if (material == DamageTargetMaterial.Player &&
            PhysicalDamageTypes.IsValid(physicalDamageType) &&
            physicalResistMitigation >= 0.08f)
        {
            physTag = "RESIST";
        }

        var combinedTag = string.IsNullOrEmpty(tag) ? physTag : tag;
        return (MathF.Max(1f, MathF.Round(raw, 1)), combinedTag);
    }
}
