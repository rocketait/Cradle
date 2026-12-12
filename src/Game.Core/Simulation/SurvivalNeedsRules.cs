using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Climb-first hunger / thirst: slow drain, food/drink restore, mild move softcap when empty.
/// Does not kill or hard-lock combat — valley play stays exploratory.
/// </summary>
public static class SurvivalNeedsRules
{
    public const float MaxNeed = 100f;

    /// <summary>~90 minutes idle to empty hunger at default tick pacing.</summary>
    public const float HungerDrainPerSecond = 0.0185f;

    /// <summary>~70 minutes idle to empty thirst.</summary>
    public const float ThirstDrainPerSecond = 0.024f;

    /// <summary>Below this, soft move penalty begins to ramp.</summary>
    public const float SoftPenaltyThreshold = 18f;

    /// <summary>At 0/0 needs, move speed multiplier floor (still walkable).</summary>
    public const float MinMoveSpeedMultiplier = 0.82f;

    public static void EnsureDefaults(PlayerCharacter character)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (character.MaxHunger <= 1f)
        {
            character.MaxHunger = MaxNeed;
        }

        if (character.MaxThirst <= 1f)
        {
            character.MaxThirst = MaxNeed;
        }

        character.Hunger = Math.Clamp(character.Hunger, 0f, character.MaxHunger);
        character.Thirst = Math.Clamp(character.Thirst, 0f, character.MaxThirst);
    }

    public static void TickDrain(PlayerCharacter character, float dtSeconds)
    {
        ArgumentNullException.ThrowIfNull(character);
        EnsureDefaults(character);
        if (dtSeconds <= 0f)
        {
            return;
        }

        character.Hunger = MathF.Max(0f, character.Hunger - HungerDrainPerSecond * dtSeconds);
        character.Thirst = MathF.Max(0f, character.Thirst - ThirstDrainPerSecond * dtSeconds);
    }

    public static float ResolveMoveSpeedMultiplier(PlayerCharacter character)
    {
        EnsureDefaults(character);
        var hungerFactor = SoftNeedFactor(character.Hunger, character.MaxHunger);
        var thirstFactor = SoftNeedFactor(character.Thirst, character.MaxThirst);
        var worst = MathF.Min(hungerFactor, thirstFactor);
        return Math.Clamp(worst, MinMoveSpeedMultiplier, 1f);
    }

    private static float SoftNeedFactor(float current, float max)
    {
        if (max <= 0.01f)
        {
            return 1f;
        }

        var pct = current / max * 100f;
        if (pct >= SoftPenaltyThreshold)
        {
            return 1f;
        }

        // Linear from 1.0 at threshold → MinMoveSpeedMultiplier at 0.
        var t = Math.Clamp(pct / SoftPenaltyThreshold, 0f, 1f);
        return MinMoveSpeedMultiplier + (1f - MinMoveSpeedMultiplier) * t;
    }

    public static (float Hunger, float Thirst)? RestoreForItem(string? itemDefinitionId)
    {
        if (string.IsNullOrWhiteSpace(itemDefinitionId))
        {
            return null;
        }

        return itemDefinitionId.Trim().ToLowerInvariant() switch
        {
            ResourceDropRules.SimpleStewId => (42f, 12f),
            ResourceDropRules.TrailBreadId => (28f, 4f),
            ResourceDropRules.RoastedMeatId => (34f, 2f),
            ResourceDropRules.HerbalTeaId => (6f, 38f),
            ResourceDropRules.TrailRationsId => (22f, 18f),
            ResourceDropRules.HerbTonicId => (4f, 10f),
            "orus-fruit" => (16f, 8f),
            "healing-salve" => (2f, 0f),
            "spirit-water-flask" => (2f, 45f),
            ResourceDropRules.WoodenBucketWaterId => (0f, 55f),
            _ => null
        };
    }

    public static void ApplyRestore(PlayerCharacter character, float hunger, float thirst)
    {
        EnsureDefaults(character);
        if (hunger > 0f)
        {
            character.Hunger = MathF.Min(character.MaxHunger, MathF.Round(character.Hunger + hunger, 1));
        }

        if (thirst > 0f)
        {
            character.Thirst = MathF.Min(character.MaxThirst, MathF.Round(character.Thirst + thirst, 1));
        }
    }
}
