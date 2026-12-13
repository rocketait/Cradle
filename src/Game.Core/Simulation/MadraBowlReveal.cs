using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Sacred Valley spirit test: dipping hands in a bowl of madra reveals the artist's first
/// Sacred Arts path type (Striker / Enforcer / Forger / Ruler) or Unsouled.
/// Deterministic from <see cref="PlayerCharacter.ResonanceSeed"/> — same seed as
/// <see cref="PersonalPathSignature"/> so the reveal matches their personal channels.
/// </summary>
public static class MadraBowlReveal
{
    /// <summary>No natural lean toward Striker/Enforcer/Forger/Ruler — Pure/empty path (book Unsouled).</summary>
    public const string Unsouled = "Unsouled";

    public static readonly IReadOnlyList<string> All =
    [
        TechniqueTypes.Striker,
        TechniqueTypes.Enforcer,
        TechniqueTypes.Forger,
        TechniqueTypes.Ruler,
        Unsouled
    ];

    public static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        All.Any(t => string.Equals(t, value.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string Normalize(string? value) =>
        All.FirstOrDefault(t => string.Equals(t, value?.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? Unsouled;

    /// <summary>Reveal path type from the character's ResonanceSeed (stable across sessions).</summary>
    public static string Reveal(PlayerCharacter character)
    {
        ArgumentNullException.ThrowIfNull(character);
        return RevealFromSeed(character.ResonanceSeed);
    }

    /// <summary>
    /// ~8% Unsouled (rare empty core), remainder split evenly across the four pillars.
    /// </summary>
    public static string RevealFromSeed(int resonanceSeed)
    {
        unchecked
        {
            uint h = (uint)(resonanceSeed == 0 ? 1337 : resonanceSeed);
            h = (h ^ 2166136261u) * 16777619u;
            h ^= h >> 13;
            h *= 1274126177u;
            var bucket = (int)(h % 100u);

            // 0..7 Unsouled; 8..30 Striker; 31..53 Enforcer; 54..76 Forger; 77..99 Ruler
            if (bucket < 8)
            {
                return Unsouled;
            }

            if (bucket < 31)
            {
                return TechniqueTypes.Striker;
            }

            if (bucket < 54)
            {
                return TechniqueTypes.Enforcer;
            }

            if (bucket < 77)
            {
                return TechniqueTypes.Forger;
            }

            return TechniqueTypes.Ruler;
        }
    }

    /// <summary>Starter Pure technique blueprint for a revealed pillar (Unsouled → Empty Palm).</summary>
    public static string? StarterTechniqueId(string pathType) =>
        Normalize(pathType) switch
        {
            TechniqueTypes.Striker => "pure-empty-palm",
            TechniqueTypes.Enforcer => "pure-soul-cloak",
            TechniqueTypes.Forger => "pure-hollow-aegis",
            TechniqueTypes.Ruler => "pure-empty-palm", // no Pure Ruler blueprint yet — palm while seeking aura
            Unsouled => "pure-empty-palm",
            _ => "pure-empty-palm"
        };

    public static string FormatRevealLine(string giverName, string pathType)
    {
        var type = Normalize(pathType);
        return type switch
        {
            Unsouled =>
                $"{giverName} watches the bowl stay still. \"Unsouled — no lean. Pure Empty Palm is still a Path. " +
                "Take the Unsouled line, then the clan teacher when you're ready.\"",
            TechniqueTypes.Striker =>
                $"{giverName} gasps as madra leaps up your arms. \"Striker! Blasts and beams — take the Striker line next.\"",
            TechniqueTypes.Enforcer =>
                $"{giverName} nods as the bowl coats your limbs. \"Enforcer! Body first — take the Enforcer line.\"",
            TechniqueTypes.Forger =>
                $"{giverName} smiles as shapes form above the bowl. \"Forger! Build outside the body — take the Forger line.\"",
            TechniqueTypes.Ruler =>
                $"{giverName} steps back as the air answers. \"Ruler! Command Vital Aura — take the Ruler line, then find aura.\"",
            _ => $"{giverName} studies the bowl. \"{type}. Follow that line.\""
        };
    }
}
