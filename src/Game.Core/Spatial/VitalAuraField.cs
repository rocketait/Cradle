using Game.Core.Models;

namespace Game.Core.Spatial;

/// <summary>
/// A single 4x4-unit ambient Vital Aura cell inside a spatial chunk.
/// Only transmitted to clients whose stage rule set allows aura perception (Copper Sight+).
/// </summary>
public sealed record VitalAuraCell(
    float CenterX,
    float CenterY,
    float CellSize,
    string Aspect,
    float Density);

/// <summary>
/// Deterministic ambient Vital Aura field generator per zone and chunk.
/// StartingValley_Center carries a low 0.2x ambient baseline with clear aspect pockets so
/// Copper Sight reveals rich cycling spots while Foundation players must sense resonance indirectly.
/// </summary>
public sealed class VitalAuraField
{
    public const float CellSize = 4f;
    public const int CellsPerChunkAxis = 4; // 4 * 4 = 16 units per chunk

    private static readonly (float X, float Y, string Aspect, float Strength, float Radius)[] StartingValleyLandmarks =
    [
        // Guaranteed gentle Pure Aura spring right near the Starting Valley origin for new Foundation characters.
        (3.5f, -3.5f, AuraAspects.Pure, 0.85f, 6.5f),
        (-10f, 8f, AuraAspects.Pure, 0.78f, 6.0f),
        // Aspected pockets surrounding the starting area for testing aspect matching & Copper Sight.
        (11f, 6f, AuraAspects.Fire, 0.90f, 6.5f),
        (-8f, -10f, AuraAspects.Water, 0.88f, 6.5f),
        (16f, -10f, AuraAspects.Sword, 0.92f, 6.5f),
        (-15f, -2f, AuraAspects.Earth, 0.85f, 6.5f),
        (2f, 14f, AuraAspects.Wind, 0.86f, 6.5f),
        (-2f, -16f, AuraAspects.Life, 0.88f, 6.5f),
        (19f, 15f, AuraAspects.Force, 0.90f, 6.5f)
    ];

    /// <summary>
    /// Samples the dominant Vital Aura aspect and density (0..1) at continuous world coordinates (x, y).
    /// </summary>
    public (string Aspect, float Density) SampleAt(string zoneId, float x, float y)
    {
        var zoneMultiplier = GetZoneAmbientMultiplier(zoneId);

        // 1. Check handcrafted landmarks in StartingValley_Center first.
        string bestAspect = AuraAspects.Pure;
        float bestStrength = 0.18f * zoneMultiplier;

        if (string.Equals(zoneId, "StartingValley_Center", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var landmark in StartingValleyLandmarks)
            {
                var dx = x - landmark.X;
                var dy = y - landmark.Y;
                var dist = MathF.Sqrt(dx * dx + dy * dy);
                if (dist < landmark.Radius)
                {
                    var falloff = 1f - (dist / landmark.Radius);
                    var strength = landmark.Strength * falloff * falloff;
                    if (strength > bestStrength)
                    {
                        bestStrength = strength;
                        bestAspect = landmark.Aspect;
                    }
                }
            }
        }

        // 2. Deterministic procedural pockets across outer chunks so exploring further always reveals aura.
        var chunk = ChunkCoord.FromPosition(x, y);
        if (chunk.X != 0 || chunk.Y != 0)
        {
            var hash = ComputeChunkHash(zoneId, chunk.X, chunk.Y);
            var pocketAspect = AuraAspects.All[(int)(hash % (uint)AuraAspects.All.Count)];
            var localX = ((hash >> 4) % 10) + 3f;
            var localY = ((hash >> 10) % 10) + 3f;
            var centerX = chunk.X * ChunkCoord.ChunkSize + localX;
            var centerY = chunk.Y * ChunkCoord.ChunkSize + localY;
            var dx = x - centerX;
            var dy = y - centerY;
            var dist = MathF.Sqrt(dx * dx + dy * dy);
            const float radius = 6.5f;

            if (dist < radius)
            {
                var falloff = 1f - (dist / radius);
                var strength = Math.Clamp(0.85f * falloff * falloff * MathF.Max(1f, zoneMultiplier), 0f, 1f);
                if (strength > bestStrength)
                {
                    bestStrength = strength;
                    bestAspect = pocketAspect;
                }
            }
        }

        return (bestAspect, Math.Clamp(bestStrength, 0f, 1f));
    }

    /// <summary>
    /// Samples all non-trivial Vital Aura cells across the chunk neighborhood for Copper Sight rendering.
    /// </summary>
    public IReadOnlyList<VitalAuraCell> SampleNeighborhood(string zoneId, ChunkCoord center, int radius = 1)
    {
        var cells = new List<VitalAuraCell>();
        const float minVisibleDensity = 0.14f;

        for (var cy = center.Y - radius; cy <= center.Y + radius; cy++)
        {
            for (var cx = center.X - radius; cx <= center.X + radius; cx++)
            {
                var baseX = cx * ChunkCoord.ChunkSize;
                var baseY = cy * ChunkCoord.ChunkSize;

                for (var iy = 0; iy < CellsPerChunkAxis; iy++)
                {
                    for (var ix = 0; ix < CellsPerChunkAxis; ix++)
                    {
                        var sampleX = baseX + (ix + 0.5f) * CellSize;
                        var sampleY = baseY + (iy + 0.5f) * CellSize;
                        var (aspect, density) = SampleAt(zoneId, sampleX, sampleY);

                        if (density >= minVisibleDensity)
                        {
                            cells.Add(new VitalAuraCell(
                                CenterX: sampleX,
                                CenterY: sampleY,
                                CellSize: CellSize,
                                Aspect: aspect,
                                Density: MathF.Round(density, 2)));
                        }
                    }
                }
            }
        }

        return cells;
    }

    private static float GetZoneAmbientMultiplier(string zoneId) =>
        string.Equals(zoneId, "StartingValley_Center", StringComparison.OrdinalIgnoreCase)
            ? 0.2f
            : 1.0f;

    private static uint ComputeChunkHash(string zoneId, int cx, int cy)
    {
        unchecked
        {
            uint hash = 2166136261u;
            foreach (var ch in zoneId)
            {
                hash = (hash ^ ch) * 16777619u;
            }
            hash = (hash ^ (uint)cx) * 16777619u;
            hash = (hash ^ (uint)cy) * 16777619u;
            return hash;
        }
    }
}
