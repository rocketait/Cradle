namespace Game.Core.Spatial;

/// <summary>
/// Shared placement helpers so projectile / orb / domain spells never bury under the heightfield.
/// </summary>
public static class SpellPlacement
{
    /// <summary>Slight lift above terrain so orbs and beams sit on the ground plane, not in it.</summary>
    public const float GroundClearance = 0.32f;

    /// <summary>
    /// Returns a world Z that is never below <paramref name="terrainZ"/> + clearance.
    /// Casting into a hillside or downhill from a rise lifts the effect onto the local surface.
    /// </summary>
    public static float ResolveWorldZ(float terrainZ, float requestedZ, float clearance = GroundClearance)
    {
        var minZ = terrainZ + MathF.Max(0f, clearance);
        return requestedZ < minZ ? minZ : requestedZ;
    }
}
