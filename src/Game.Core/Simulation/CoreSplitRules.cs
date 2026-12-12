using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Shared core-splitting helpers used by live simulation and offline admin tools.
/// </summary>
public static class CoreSplitRules
{
    public const int MaxCoresPerCharacter = 3;
    public const float MinMadraMaxToSplit = 60f;
    public const float DefaultRetentionRatio = 0.40f;

    /// <summary>
    /// Admin/testing split: creates another core (up to <see cref="MaxCoresPerCharacter"/>).
    /// Bypasses Channel Burn and MadraMax gates so testers can stand up multi-core characters quickly.
    /// Still preserves density on both halves and uses the character's retention ratio (default 40/40).
    /// </summary>
    public static bool TryForceAdminSplit(PlayerCharacter ch, out PlayerCore? twinCore, out string message)
    {
        ch.EnsureActiveCore();

        if (ch.Cores.Count >= MaxCoresPerCharacter)
        {
            twinCore = null;
            message = $"Maximum of {MaxCoresPerCharacter} cores reached.";
            return false;
        }

        var source = ch.EnsureActiveCore();
        if (source.MadraMax < MinMadraMaxToSplit)
        {
            // Admin convenience: top the active core up so the normal 40/40 split math still works.
            source.MadraMax = MinMadraMaxToSplit;
            source.MadraCurrent = Math.Clamp(source.MadraCurrent, 0f, source.MadraMax);
        }

        var retention = Math.Clamp(
            ch.CoreSplitRetentionRatio <= 0f ? DefaultRetentionRatio : ch.CoreSplitRetentionRatio,
            0.25f,
            0.50f);
        var splitMax = MathF.Max(20f, MathF.Round(source.MadraMax * retention, 1));
        var splitCurrent = MathF.Round(source.MadraCurrent * retention, 1);

        source.MadraMax = splitMax;
        source.MadraCurrent = Math.Clamp(
            splitCurrent,
            -splitMax * source.UnderchargeLimitRatio,
            splitMax * source.OverchargeLimitRatio);
        source.OverchargeFatigue = 0f;
        source.UnderchargeFatigue = 0f;

        var nextIndex = ch.Cores.Count;
        twinCore = new PlayerCore
        {
            Id = Guid.NewGuid(),
            CharacterId = ch.Id,
            CoreIndex = nextIndex,
            Name = nextIndex == 1 ? "Twin Core" : $"Core {nextIndex + 1}",
            AspectCompositionJson = source.AspectCompositionJson,
            ActiveCyclingTechnique = CyclingTechniques.Balanced,
            TargetPurifyAspect = source.TargetPurifyAspect,
            TargetAspectRatioJson = source.TargetAspectRatioJson,
            MadraCurrent = source.MadraCurrent,
            MadraMax = splitMax,
            CoreDensity = source.CoreDensity,
            CoreSwingThreshold = source.CoreSwingThreshold,
            OverchargeLimitRatio = source.OverchargeLimitRatio,
            UnderchargeLimitRatio = source.UnderchargeLimitRatio,
            MadraRegenRate = source.MadraRegenRate,
            CycleEfficiencyMultiplier = source.CycleEfficiencyMultiplier,
            FocusEfficiencyMultiplier = source.FocusEfficiencyMultiplier,
            CoreGrowthMultiplier = source.CoreGrowthMultiplier,
            OverchargeFatigue = 0f,
            UnderchargeFatigue = 0f,
            CreatedAt = DateTime.UtcNow
        };

        ch.Cores.Add(twinCore);
        ch.SyncMirrorsFromActiveCore();
        ch.LastSeenAt = DateTime.UtcNow;

        var retainedPct = MathF.Round(retention * 100f);
        message =
            $"Admin split created {twinCore.Name}. Both cores kept {retainedPct:F0}% Max Madra and full Core Density ({ch.Cores.Count}/{MaxCoresPerCharacter}).";
        return true;
    }
}
