namespace Game.Core.Models;

/// <summary>
/// Single continuous CoreDensity progression scale with advancement stage breakpoints.
/// Because CoreDensity is monotonic across stages (never reset to 0 on breakthrough),
/// Vital Aura density comparisons and affinity-shift resistance depend solely on CoreDensity
/// without needing separate stage lookups.
/// </summary>
public static class CoreDensityScale
{
    public const float FoundationFloor = 0f;
    public const float CopperBreakpoint = 100f;
    public const float IronBreakpoint = 200f;
    public const float JadeBreakpoint = 300f;
    public const float GoldBreakpoint = 400f;
    public const float MaxSupportedDensity = 500f;

    /// <summary>
    /// Returns the continuous CoreDensity bracket [Floor, Ceiling] for a given advancement stage.
    /// </summary>
    public static (float Floor, float Ceiling) GetStageRange(string? stage) =>
        (stage?.Trim().ToLowerInvariant()) switch
        {
            "foundation" => (FoundationFloor, CopperBreakpoint),
            "copper" => (CopperBreakpoint, IronBreakpoint),
            "iron" => (IronBreakpoint, JadeBreakpoint),
            "jade" => (JadeBreakpoint, GoldBreakpoint),
            _ => (GoldBreakpoint, MaxSupportedDensity)
        };

    /// <summary>
    /// Computes 0–100% progress within the character's current stage bracket for HUD bar rendering.
    /// </summary>
    public static float GetStageProgressPercent(string? stage, float coreDensity)
    {
        var (floor, ceiling) = GetStageRange(stage);
        var span = MathF.Max(1f, ceiling - floor);
        return Math.Clamp(((coreDensity - floor) / span) * 100f, 0f, 100f);
    }

    /// <summary>
    /// Maps a character's single continuous CoreDensity directly onto the same density tier scale
    /// as Vital Aura cells (0 -> 0.60x, 100/Copper -> 1.25x, 200/Iron -> 1.90x, 300/Jade -> 2.55x).
    /// No stage lookup required.
    /// </summary>
    public static float ToDensityRating(float coreDensity) =>
        0.60f + (MathF.Max(0f, coreDensity) / 100f) * 0.65f;

    /// <summary>
    /// Affinity-shift resistance derived directly from continuous CoreDensity (no stage lookup required):
    /// 0 -> 1.0x, 100/Copper -> 2.5x, 200/Iron -> 4.0x, 300/Jade -> 5.5x.
    /// </summary>
    public static float GetAffinityShiftResistance(float coreDensity) =>
        1.0f + (MathF.Max(0f, coreDensity) / 100f) * 1.5f;

    /// <summary>
    /// Ensures a character's CoreDensity sits within their stage's continuous bracket.
    /// Automatically promotes legacy pre-continuous rows (e.g., Copper with 0..100 density) onto [Floor, Ceiling].
    /// </summary>
    public static float AlignToStage(string? stage, float coreDensity)
    {
        var (floor, ceiling) = GetStageRange(stage);
        var clamped = MathF.Max(0f, coreDensity);

        // Legacy compatibility: if a Copper+ character was saved with a 0..100 stage-local value, lift onto [floor, ceiling].
        if (floor > 0f && clamped < floor)
        {
            clamped = floor + Math.Clamp(clamped, 0f, ceiling - floor);
        }

        return Math.Clamp(clamped, floor, ceiling);
    }
}
