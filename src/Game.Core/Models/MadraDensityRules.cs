namespace Game.Core.Models;

/// <summary>
/// Climb-first madra density rules: effective pool = density × madra, cast costs / duration / range
/// scale from a data-driven stage table. Keeps <see cref="CoreDensityScale"/> aura/combat formulas intact.
/// </summary>
public static class MadraDensityRules
{
    /// <summary>Typical authored Forger blade TTL used as the Copper-anchor duration (scale = 1).</summary>
    public const float ForgerAnchorSeconds = 16f;

    /// <summary>
    /// Multiplier on catalog <c>MadraCost</c> before dividing by pool factor.
    /// At Foundation (pool ~0.60) a default Striker (16) spends ~53 display Madra → ~1–2 casts from 100.
    /// </summary>
    public const float CastCostIntensity = 2.0f;

    /// <summary>Ruler techniques at or above this authored cost are treated as large-scale domains.</summary>
    public const float LargeRulerMadraCostThreshold = 18f;

    /// <summary>Large Ruler domains require at least Copper-breakpoint density.</summary>
    public const float LargeRulerMinCoreDensity = CoreDensityScale.CopperBreakpoint;

    /// <summary>
    /// Data-driven stage anchors for pool / duration / range interpolation.
    /// Pool factors match <see cref="CoreDensityScale.ToDensityRating"/> at each floor.
    /// </summary>
    public static IReadOnlyList<StageDensityRow> StageTable { get; } =
    [
        new StageDensityRow(
            Stage: "Foundation",
            DensityFloor: CoreDensityScale.FoundationFloor,
            DensityCeiling: CoreDensityScale.CopperBreakpoint,
            PoolFactorAtFloor: CoreDensityScale.ToDensityRating(CoreDensityScale.FoundationFloor),
            ForgerDurationSecondsAtFloor: 1f,
            RangeScaleAtFloor: 0.85f),
        new StageDensityRow(
            Stage: "Copper",
            DensityFloor: CoreDensityScale.CopperBreakpoint,
            DensityCeiling: CoreDensityScale.IronBreakpoint,
            PoolFactorAtFloor: CoreDensityScale.ToDensityRating(CoreDensityScale.CopperBreakpoint),
            ForgerDurationSecondsAtFloor: ForgerAnchorSeconds,
            RangeScaleAtFloor: 1.15f),
        new StageDensityRow(
            Stage: "Iron",
            DensityFloor: CoreDensityScale.IronBreakpoint,
            DensityCeiling: CoreDensityScale.JadeBreakpoint,
            PoolFactorAtFloor: CoreDensityScale.ToDensityRating(CoreDensityScale.IronBreakpoint),
            ForgerDurationSecondsAtFloor: 32f,
            RangeScaleAtFloor: 1.45f),
        new StageDensityRow(
            Stage: "Jade",
            DensityFloor: CoreDensityScale.JadeBreakpoint,
            DensityCeiling: CoreDensityScale.GoldBreakpoint,
            PoolFactorAtFloor: CoreDensityScale.ToDensityRating(CoreDensityScale.JadeBreakpoint),
            ForgerDurationSecondsAtFloor: 60f,
            RangeScaleAtFloor: 1.85f),
        new StageDensityRow(
            Stage: "Gold",
            DensityFloor: CoreDensityScale.GoldBreakpoint,
            DensityCeiling: CoreDensityScale.MaxSupportedDensity,
            PoolFactorAtFloor: CoreDensityScale.ToDensityRating(CoreDensityScale.GoldBreakpoint),
            ForgerDurationSecondsAtFloor: 75f,
            RangeScaleAtFloor: 2.15f)
    ];

    /// <summary>
    /// Pool factor reused from <see cref="CoreDensityScale.ToDensityRating"/> so aura comparisons stay aligned.
    /// </summary>
    public static float ResolvePoolFactor(float coreDensity) =>
        CoreDensityScale.ToDensityRating(coreDensity);

    /// <summary>Effective madra = displayed madra × density pool factor.</summary>
    public static float EffectiveMadra(float madraAmount, float coreDensity) =>
        madraAmount * ResolvePoolFactor(coreDensity);

    /// <summary>
    /// Converts an authored technique Madra cost into display-bar Madra spend.
    /// Denser cores pay less of the visible bar per cast (each point is "worth" more).
    /// </summary>
    public static float ResolveDisplayMadraCost(
        float authoredMadraCost,
        float coreDensity,
        float masteryCostMultiplier = 1f,
        float tuningCostMultiplier = 1f,
        float skillCostMultiplier = 1f)
    {
        var pool = MathF.Max(0.05f, ResolvePoolFactor(coreDensity));
        var effective = MathF.Max(
            1f,
            authoredMadraCost *
            CastCostIntensity *
            MathF.Max(0.05f, masteryCostMultiplier) *
            MathF.Max(0f, tuningCostMultiplier) *
            MathF.Max(0.05f, skillCostMultiplier));
        return effective / pool;
    }

    public static bool IsLargeRulerTechnique(string? techniqueType, float madraCost, float powerMultiplier) =>
        string.Equals(techniqueType, TechniqueTypes.Ruler, StringComparison.OrdinalIgnoreCase) &&
        (madraCost >= LargeRulerMadraCostThreshold || powerMultiplier >= 1.05f);

    /// <summary>
    /// Density gate for climb-first technique access (large Ruler domains locked until Copper density).
    /// </summary>
    public static bool MeetsTechniqueDensityGate(
        string? techniqueType,
        float madraCost,
        float powerMultiplier,
        float coreDensity,
        out string reason)
    {
        if (IsLargeRulerTechnique(techniqueType, madraCost, powerMultiplier) &&
            coreDensity < LargeRulerMinCoreDensity)
        {
            reason =
                $"Large Ruler techniques require Copper-grade core density " +
                $"({LargeRulerMinCoreDensity:F0}+; currently {coreDensity:F0}).";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    /// <summary>
    /// Multiplier on authored effect durations. Copper anchor (~16s Forger) stays ~1.0×;
    /// Foundation ~1s, Jade ~60s for that same base.
    /// </summary>
    public static float ResolveDurationScale(float coreDensity)
    {
        var targetSeconds = InterpolateStageTable(coreDensity, static row => row.ForgerDurationSecondsAtFloor);
        return MathF.Max(0.05f, targetSeconds / ForgerAnchorSeconds);
    }

    /// <summary>Soft range / radius multiplier from the stage table.</summary>
    public static float ResolveRangeScale(float coreDensity) =>
        MathF.Max(0.5f, InterpolateStageTable(coreDensity, static row => row.RangeScaleAtFloor));

    public static float ScaleDurationSeconds(float baseDurationSeconds, float coreDensity) =>
        MathF.Max(0.05f, baseDurationSeconds * ResolveDurationScale(coreDensity));

    public static float ScaleRange(float baseRange, float coreDensity) =>
        MathF.Max(0.25f, baseRange * ResolveRangeScale(coreDensity));

    private static float InterpolateStageTable(float coreDensity, Func<StageDensityRow, float> selector)
    {
        var table = StageTable;
        var d = Math.Clamp(coreDensity, table[0].DensityFloor, table[^1].DensityCeiling);

        for (var i = 0; i < table.Count - 1; i++)
        {
            var a = table[i];
            var b = table[i + 1];
            if (d <= b.DensityFloor || i == table.Count - 2)
            {
                var span = MathF.Max(1f, b.DensityFloor - a.DensityFloor);
                var t = Math.Clamp((d - a.DensityFloor) / span, 0f, 1f);
                return Lerp(selector(a), selector(b), t);
            }
        }

        return selector(table[^1]);
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}

/// <summary>One row of the climb-first stage / density tuning table.</summary>
public readonly record struct StageDensityRow(
    string Stage,
    float DensityFloor,
    float DensityCeiling,
    float PoolFactorAtFloor,
    float ForgerDurationSecondsAtFloor,
    float RangeScaleAtFloor);
