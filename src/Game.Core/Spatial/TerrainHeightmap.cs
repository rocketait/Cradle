namespace Game.Core.Spatial;

/// <summary>
/// Deterministic continuous terrain heightfield for natural rolling hills, ridges, and valley basins.
/// Shared mathematically with the TypeScript client renderer so untouched rolling terrain needs
/// zero per-tile SQL rows or network traffic while matching server movement physics exactly.
/// </summary>
public static class TerrainHeightmap
{
    public const float MinSculptedZ = -3.0f;
    public const float MaxSculptedZ = 5.0f;

    /// <summary>
    /// Evaluates the natural baseline terrain elevation Z at continuous world coordinate (x, y)
    /// before any admin-sculpted <see cref="Game.Core.Models.TerrainVertex"/> overrides.
    /// </summary>
    public static float EvaluateBaseZ(string? zoneId, float x, float y)
    {
        // Keep the central Sacred Valley courtyard (Origin, Meditation Plinth, Pavilion, Cellar entrance)
        // smoothly level at Z = 0 so starter architecture sits flush on flat ground, then roll into
        // scenic hills and valley basins right beyond the clearing.
        const float clearingCenterX = 3.5f;
        const float clearingCenterY = -3.5f;
        const float flatRadius = 10.5f;
        const float blendSpan = 7.0f;

        var dx = x - clearingCenterX;
        var dy = y - clearingCenterY;
        var dist = MathF.Sqrt(dx * dx + dy * dy);
        if (dist <= flatRadius)
        {
            return 0f;
        }

        var t = Math.Clamp((dist - flatRadius) / blendSpan, 0f, 1f);
        var blend = t * t * (3f - 2f * t); // smoothstep

        // Deterministic zone phase shift so future zones have distinct rolling silhouettes.
        var zoneOffset = GetZonePhase(zoneId);

        // Multi-octave rolling hills (max natural gradient ~0.24 Z/tile -> smoothly walkable 360° everywhere).
        var h1 = MathF.Sin(x * 0.095f + 0.45f + zoneOffset) * MathF.Cos(y * 0.085f - 0.35f + zoneOffset * 0.5f) * 1.45f;
        var h2 = MathF.Sin((x + y) * 0.052f - 0.65f - zoneOffset * 0.7f) * 0.90f;
        var h3 = MathF.Cos(x * 0.145f - y * 0.115f + 1.15f + zoneOffset * 0.3f) * 0.38f;

        // Slight upward bias (+0.30) frames Sacred Valley with gently rising foothills & sunlit ridges.
        var raw = h1 + h2 + h3 + 0.30f;
        return MathF.Round(raw * blend * 1000f) / 1000f;
    }

    private static float GetZonePhase(string? zoneId)
    {
        if (string.IsNullOrWhiteSpace(zoneId) ||
            string.Equals(zoneId.Trim(), "StartingValley_Center", StringComparison.OrdinalIgnoreCase))
        {
            return 0f;
        }

        unchecked
        {
            var hash = 17;
            foreach (var ch in zoneId.Trim())
            {
                hash = hash * 31 + char.ToLowerInvariant(ch);
            }
            return (Math.Abs(hash) % 628) / 100f;
        }
    }
}
