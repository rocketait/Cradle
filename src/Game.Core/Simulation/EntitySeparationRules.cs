namespace Game.Core.Simulation;

/// <summary>
/// Soft bumper-car separation between living bodies (players, NPCs, mobile animals/carts).
/// Resolves penetration with mass-weighted pushes so entities bump instead of stacking.
/// </summary>
public static class EntitySeparationRules
{
    public const float PlayerRadius = 0.42f;
    public const float NpcRadius = 0.40f;
    public const float AnimalRadius = 0.55f;
    public const float CartRadius = 0.62f;

    /// <summary>Fraction of overlap corrected per resolve pass (0–1). Soft feel, not hard walls.</summary>
    public const float Softness = 0.62f;

    /// <summary>Max |ΔZ| for two bodies to collide (same floor band).</summary>
    public const float ZTolerance = 0.85f;

    public const float PlayerMass = 1f;
    public const float NpcMass = 1f;
    public const float AnimalMass = 1.35f;
    public const float CartMass = 1.8f;

    /// <summary>
    /// If two circles overlap, pushes them apart along the contact normal.
    /// Heavier bodies move less. Returns true when a correction was applied.
    /// </summary>
    public static bool TrySeparate(
        ref float ax,
        ref float ay,
        float radiusA,
        float massA,
        ref float bx,
        ref float by,
        float radiusB,
        float massB,
        float softness = Softness)
    {
        var dx = bx - ax;
        var dy = by - ay;
        var distSq = dx * dx + dy * dy;
        var minDist = radiusA + radiusB;
        if (minDist <= 0.01f)
        {
            return false;
        }

        if (distSq >= minDist * minDist)
        {
            return false;
        }

        float nx;
        float ny;
        float dist;
        if (distSq < 0.000001f)
        {
            // Exact overlap — nudge along +X so the next tick can diverge.
            nx = 1f;
            ny = 0f;
            dist = 0f;
        }
        else
        {
            dist = MathF.Sqrt(distSq);
            nx = dx / dist;
            ny = dy / dist;
        }

        var penetration = minDist - dist;
        var correct = penetration * Math.Clamp(softness, 0.05f, 1f);
        var totalMass = MathF.Max(0.01f, massA + massB);
        var pushA = correct * (massB / totalMass);
        var pushB = correct * (massA / totalMass);

        ax -= nx * pushA;
        ay -= ny * pushA;
        bx += nx * pushB;
        by += ny * pushB;
        return true;
    }

    public static float RadiusForMobileContainer(string? containerType)
    {
        if (string.Equals(containerType, Models.ContainerTypes.Cart, StringComparison.OrdinalIgnoreCase))
        {
            return CartRadius;
        }

        return AnimalRadius;
    }

    public static float MassForMobileContainer(string? containerType)
    {
        if (string.Equals(containerType, Models.ContainerTypes.Cart, StringComparison.OrdinalIgnoreCase))
        {
            return CartMass;
        }

        return AnimalMass;
    }
}
