namespace Game.Core.Models;

/// <summary>
/// Stable ids for derived player attributes and Sacred Artist combat scales.
/// Values are computed (stage + affinities + skills) — not persisted as columns.
/// </summary>
public static class AttributeIds
{
    public const string Strength = "str";
    public const string Constitution = "con";
    public const string Dexterity = "dex";
    public const string Quickness = "quickness";
    public const string ResistSlash = "resist-slash";
    public const string ResistCrush = "resist-crush";
    public const string ResistThrust = "resist-thrust";
    public const string MadraRegen = "madra-regen";
    public const string ChannelToughness = "channel-toughness";
    public const string ChannelingPower = "channeling-power";
    public const string ManaManipulation = "mana-manipulation";
}

/// <summary>
/// Fully resolved effective stats for combat, movement, regen, and technique wiring.
/// Affinities mirror the active core's aspect mix (Sacred Arts path affinities).
/// </summary>
public sealed record PlayerStatSheet(
    float Strength,
    float Constitution,
    float Dexterity,
    float Quickness,
    float ResistSlash,
    float ResistCrush,
    float ResistThrust,
    /// <summary>Additive multiplier on passive Madra regen from Sacred Artist skills (climb-soft; items/buffs dominate later).</summary>
    float MadraRegenBonus,
    /// <summary>Fraction subtracted from channel strain application (0..~0.15 from skills alone).</summary>
    float ChannelToughnessBonus,
    /// <summary>Additive multiplier on technique / Enforcer strike power from channeling practice.</summary>
    float ChannelingPowerBonus,
    /// <summary>Soft weave/cast settling bonus from Mana Manipulation (does not rewrite Madra formulas).</summary>
    float ManaManipulationBonus,
    IReadOnlyDictionary<string, float> AffinityWeights);
