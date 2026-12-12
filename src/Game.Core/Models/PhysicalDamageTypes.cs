namespace Game.Core.Models;

/// <summary>
/// Mundane physical hit taxonomy (slash / crush / thrust). Sacred Arts techniques usually omit this
/// and rely on elemental aspect resists instead; weapon attacks always carry a physical type.
/// </summary>
public static class PhysicalDamageTypes
{
    public const string Slash = "slash";
    public const string Crush = "crush";
    public const string Thrust = "thrust";

    private static readonly HashSet<string> Valid = new(StringComparer.OrdinalIgnoreCase)
    {
        Slash, Crush, Thrust
    };

    public static bool IsValid(string? type) =>
        !string.IsNullOrWhiteSpace(type) && Valid.Contains(type.Trim());

    public static string? NormalizeOrNull(string? type)
    {
        if (string.IsNullOrWhiteSpace(type))
        {
            return null;
        }

        var trimmed = type.Trim().ToLowerInvariant();
        return Valid.Contains(trimmed) ? trimmed : null;
    }

    /// <summary>
    /// Infers physical damage type from an item action id (e.g. sword <c>slash</c>, spear <c>thrust</c>).
    /// </summary>
    public static string? FromItemActionId(string? actionId)
    {
        if (string.IsNullOrWhiteSpace(actionId))
        {
            return null;
        }

        var id = actionId.Trim().ToLowerInvariant();
        if (id is "slash" or "cut" or "cleave" or "chop")
        {
            return Slash;
        }

        if (id is "thrust" or "stab" or "pierce" or "backstab")
        {
            return Thrust;
        }

        if (id is "crush" or "bash" or "smash" or "pound")
        {
            return Crush;
        }

        return null;
    }
}
