namespace Game.Core.Models;

/// <summary>
/// Active Sacred Arts core cycling mode for a player in the simulation loop.
/// </summary>
public enum CoreAction
{
    None = 0,

    /// <summary>
    /// Draws ambient Vital Aura into the core. Matching aura fills & overfills cleanly;
    /// compatible non-matching aura gradually shifts CoreAspect; opposite aura is rejected.
    /// </summary>
    Cycle = 1,

    /// <summary>
    /// Compresses stored Madra inside the core to raise CoreDensity toward the next stage breakthrough.
    /// </summary>
    Focus = 2
}

/// <summary>
/// Gameplay traits for a Vital Aura / Core Madra aspect, including opposite pairings
/// and its default placeholder Striker visual style.
/// </summary>
public sealed record AuraAspectTrait(
    string Name,
    string? OppositeAspect,
    string StrikerStyle,
    string StrikerLabel,
    float StrikerRange);

/// <summary>
/// Supported Vital Aura and Core Madra aspects with elemental opposition and Striker traits.
/// </summary>
public static class AuraAspects
{
    public const string Pure = "Pure";
    public const string Fire = "Fire";
    public const string Earth = "Earth";
    public const string Wind = "Wind";
    public const string Water = "Water";
    public const string Force = "Force";
    public const string Life = "Life";
    public const string Sword = "Sword";
    public const string Light = "Light";
    public const string Dreams = "Dreams";
    public const string Venom = "Venom";
    public const string Heat = "Heat";

    /// <summary>Lore aliases accepted by <see cref="Normalize"/> / <see cref="IsValid"/>.</summary>
    private static readonly Dictionary<string, string> Aliases =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Dream"] = Dreams,
            ["Poison"] = Venom
        };

    private static readonly Dictionary<string, AuraAspectTrait> TraitMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            // Pure is the universal Foundation canvas: no opposite, shifts rapidly into any aspect.
            [Pure] = new(Pure, OppositeAspect: null, StrikerStyle: "Beam", StrikerLabel: "Empty Palm Beam", StrikerRange: 7.5f),
            [Fire] = new(Fire, OppositeAspect: Water, StrikerStyle: "Flame", StrikerLabel: "Dragon's Breath", StrikerRange: 6.5f),
            [Water] = new(Water, OppositeAspect: Fire, StrikerStyle: "Blast", StrikerLabel: "Tidal Surge", StrikerRange: 7.5f),
            [Earth] = new(Earth, OppositeAspect: Wind, StrikerStyle: "Blast", StrikerLabel: "Titan's Shatter", StrikerRange: 6.5f),
            [Wind] = new(Wind, OppositeAspect: Earth, StrikerStyle: "Slash", StrikerLabel: "Gale Crescent", StrikerRange: 8.5f),
            [Life] = new(Life, OppositeAspect: Sword, StrikerStyle: "Beam", StrikerLabel: "Verdant Ray", StrikerRange: 7.5f),
            [Sword] = new(Sword, OppositeAspect: Life, StrikerStyle: "Slash", StrikerLabel: "Endless Edge", StrikerRange: 8.0f),
            [Force] = new(Force, OppositeAspect: null, StrikerStyle: "Blast", StrikerLabel: "Kinetic Pulse", StrikerRange: 7.0f),
            // Sacred Valley aspects: Light/Dreams/Heat mix freely (Wei, Heaven's Glory, Holy Wind); Venom stands alone.
            [Light] = new(Light, OppositeAspect: null, StrikerStyle: "Beam", StrikerLabel: "Foxfire Lance", StrikerRange: 8.0f),
            [Dreams] = new(Dreams, OppositeAspect: null, StrikerStyle: "Blast", StrikerLabel: "Mirage Pulse", StrikerRange: 7.0f),
            [Venom] = new(Venom, OppositeAspect: null, StrikerStyle: "Blast", StrikerLabel: "Serpent Fang", StrikerRange: 6.5f),
            [Heat] = new(Heat, OppositeAspect: Water, StrikerStyle: "Flame", StrikerLabel: "Glory Beam", StrikerRange: 7.0f)
        };

    public static readonly IReadOnlyList<string> All =
    [
        Pure, Fire, Earth, Wind, Water, Force, Life, Sword, Light, Dreams, Venom, Heat
    ];

    /// <summary>
    /// Aspects that exist naturally as ambient Vital Aura in the world (Pure Madra only comes from internal core regeneration).
    /// </summary>
    public static readonly IReadOnlyList<string> WorldAuraAspects =
    [
        Fire, Earth, Wind, Water, Force, Life, Sword, Light, Dreams, Venom, Heat
    ];

    public static bool IsValid(string? aspect)
    {
        if (string.IsNullOrWhiteSpace(aspect))
        {
            return false;
        }

        var key = aspect.Trim();
        return TraitMap.ContainsKey(key) || Aliases.ContainsKey(key);
    }

    public static bool IsValidWorldAura(string? aspect) =>
        IsValid(aspect) && !string.Equals(Normalize(aspect), Pure, StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string? aspect)
    {
        if (string.IsNullOrWhiteSpace(aspect))
        {
            return Pure;
        }

        var key = aspect.Trim();
        if (Aliases.TryGetValue(key, out var alias))
        {
            key = alias;
        }

        return TraitMap.TryGetValue(key, out var trait) ? trait.Name : Pure;
    }

    public static AuraAspectTrait GetTrait(string? aspect)
    {
        var normalized = Normalize(aspect);
        return TraitMap.TryGetValue(normalized, out var trait) ? trait : TraitMap[Pure];
    }

    /// <summary>
    /// Returns true if two aspects are fundamentally opposed and cannot be cycled into each other.
    /// </summary>
    public static bool AreOpposites(string? coreAspect, string? ambientAspect)
    {
        var core = GetTrait(coreAspect);
        var ambient = GetTrait(ambientAspect);

        return (core.OppositeAspect is not null &&
                core.OppositeAspect.Equals(ambient.Name, StringComparison.OrdinalIgnoreCase)) ||
               (ambient.OppositeAspect is not null &&
                ambient.OppositeAspect.Equals(core.Name, StringComparison.OrdinalIgnoreCase));
    }
}
