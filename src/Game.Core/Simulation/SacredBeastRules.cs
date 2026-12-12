using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Foundation for animals that soak Madra long enough to ascend into Sacred Beasts (Cradle lore).
/// No live wildlife AI yet — catalogs + progression helpers so butchering / NPC work can land later.
/// </summary>
public static class SacredBeastRules
{
    /// <summary>Roughly a full day of continuous Madra-rich exposure before ascent is possible.</summary>
    public const float MinExposureSecondsForAscent = 86_400f;

    /// <summary>Copper-band density proxy — animals need meaningful Madra saturation, not a brief spark.</summary>
    public const float MinMadraDensityForAscent = 100f;

    public static class SpeciesIds
    {
        public const string ValleyDeer = "valley-deer";
        public const string IronhideBoar = "ironhide-boar";
        public const string SpiritOwl = "spirit-owl";
    }

    /// <summary>Catalog stub for future wildlife / remount NPCs.</summary>
    public sealed record CreatureSpeciesDefinition(
        string Id,
        string Name,
        string Description,
        string PreferredAuraAspect,
        float BaseHealth,
        bool CanBecomeSacred,
        float SacredExposureScale = 1f);

    /// <summary>
    /// Runtime progression payload future creature entities will carry (SQL later).
    /// </summary>
    public sealed class CreatureProgress
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string SpeciesId { get; set; } = string.Empty;
        public bool IsSacredBeast { get; set; }
        public float MadraExposureSeconds { get; set; }
        public float AccumulatedMadraDensity { get; set; }
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        public CreatureProgress Clone() => new()
        {
            Id = Id,
            SpeciesId = SpeciesId,
            IsSacredBeast = IsSacredBeast,
            MadraExposureSeconds = MadraExposureSeconds,
            AccumulatedMadraDensity = AccumulatedMadraDensity,
            UpdatedAt = UpdatedAt
        };
    }

    private static readonly CreatureSpeciesDefinition[] Species =
    [
        new(SpeciesIds.ValleyDeer, "Valley Deer",
            "Mundane grazers of the Sacred Valley. Long Life-aura soaks can wake a sacred bloodline.",
            AuraAspects.Life, BaseHealth: 60f, CanBecomeSacred: true, SacredExposureScale: 1f),
        new(SpeciesIds.IronhideBoar, "Ironhide Boar",
            "Thick-skinned foragers. Earth Madra exposure toughens them toward sacred ironhide forms.",
            AuraAspects.Earth, BaseHealth: 90f, CanBecomeSacred: true, SacredExposureScale: 1.15f),
        new(SpeciesIds.SpiritOwl, "Spirit Owl",
            "Night hunters already half-aware of Vital Aura. Ascend faster under Wind / Life skies.",
            AuraAspects.Wind, BaseHealth: 40f, CanBecomeSacred: true, SacredExposureScale: 0.85f)
    ];

    private static readonly Dictionary<string, CreatureSpeciesDefinition> ById =
        Species.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<CreatureSpeciesDefinition> AllSpecies => Species;

    public static CreatureSpeciesDefinition? GetSpecies(string? speciesId) =>
        !string.IsNullOrWhiteSpace(speciesId) && ById.TryGetValue(speciesId.Trim(), out var def) ? def : null;

    /// <summary>
    /// Accumulates Madra exposure while the creature rests in dense ambient aura.
    /// Climb-first: short dips do almost nothing; long soaks matter.
    /// </summary>
    public static void TickMadraExposure(
        CreatureProgress progress,
        float ambientDensity,
        float ambientAmount,
        float dtSeconds,
        string? ambientAspect = null)
    {
        ArgumentNullException.ThrowIfNull(progress);
        if (progress.IsSacredBeast || dtSeconds <= 0f)
        {
            return;
        }

        var species = GetSpecies(progress.SpeciesId);
        if (species is null || !species.CanBecomeSacred)
        {
            return;
        }

        if (ambientDensity < 0.35f || ambientAmount < 40f)
        {
            return;
        }

        var aspectBonus = 1f;
        if (!string.IsNullOrWhiteSpace(ambientAspect) &&
            string.Equals(AuraAspects.Normalize(ambientAspect), species.PreferredAuraAspect, StringComparison.OrdinalIgnoreCase))
        {
            aspectBonus = 1.35f;
        }

        var scale = Math.Clamp(species.SacredExposureScale, 0.5f, 2f) * aspectBonus;
        progress.MadraExposureSeconds += dtSeconds * scale;
        // Soft density soak — never jumps past Lord-band casually.
        progress.AccumulatedMadraDensity = Math.Clamp(
            progress.AccumulatedMadraDensity + ambientDensity * dtSeconds * 0.02f * scale,
            0f,
            450f);
        progress.UpdatedAt = DateTime.UtcNow;
    }

    public static bool MeetsSacredAscentThreshold(CreatureProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        if (progress.IsSacredBeast)
        {
            return true;
        }

        var species = GetSpecies(progress.SpeciesId);
        if (species is null || !species.CanBecomeSacred)
        {
            return false;
        }

        return progress.MadraExposureSeconds >= MinExposureSecondsForAscent &&
               progress.AccumulatedMadraDensity >= MinMadraDensityForAscent;
    }

    /// <summary>Marks the creature sacred when thresholds are met. Returns true on a new ascent.</summary>
    public static bool TryAscendToSacredBeast(CreatureProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        if (progress.IsSacredBeast || !MeetsSacredAscentThreshold(progress))
        {
            return false;
        }

        progress.IsSacredBeast = true;
        progress.UpdatedAt = DateTime.UtcNow;
        return true;
    }

    /// <summary>Butchering loot stubs for future carcasses (mundane vs sacred).</summary>
    public static IReadOnlyList<ResourceDropRules.ResourceDrop> ButcherLootFor(CreatureProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        var meat = progress.IsSacredBeast ? 3 : 2;
        var hide = progress.IsSacredBeast ? 2 : 1;
        var drops = new List<ResourceDropRules.ResourceDrop>
        {
            new(ResourceDropRules.RawMeatId, meat),
            new(ResourceDropRules.AnimalHideId, hide)
        };

        if (progress.IsSacredBeast)
        {
            // Rare sacred byproduct — future alchemy / remnant hooks.
            drops.Add(new ResourceDropRules.ResourceDrop("lowgrade-scale", 1));
        }

        return drops;
    }

    /// <summary>Default carcass drops when no live creature progress is available yet.</summary>
    public static IReadOnlyList<ResourceDropRules.ResourceDrop> MundaneButcherLoot() =>
    [
        new(ResourceDropRules.RawMeatId, 2),
        new(ResourceDropRules.AnimalHideId, 1)
    ];
}
