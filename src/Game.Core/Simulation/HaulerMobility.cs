using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Named mobility profiles for Cart / Pack Animal / future climbing rams / ephemeral Phantom Hands.
/// Follow logic stays shared in <c>StepFollowingContainersLocked</c>; only these options differ.
/// </summary>
public static class HaulerMobilityProfiles
{
    public const string Cart = "Cart";
    public const string PackMule = "PackMule";
    public const string PhantomHands = "PhantomHands";
    /// <summary>Future: pack animals that may use stairs and (when added) ramps.</summary>
    public const string ClimbingRam = "ClimbingRam";

    public static string Normalize(string? profile) =>
        string.IsNullOrWhiteSpace(profile) ? PackMule : profile.Trim();

    public static string DefaultForContainerType(string? containerType) =>
        containerType switch
        {
            ContainerTypes.Cart => Cart,
            ContainerTypes.PackAnimal => PackMule,
            _ => PackMule
        };
}

/// <summary>
/// Per-hauler movement limits. Add new flags here when ramps / bridges / water fords appear —
/// do not fork the follow stepper per creature type.
/// </summary>
public readonly record struct HaulerMobilityOptions(
    bool CanUseStairs,
    bool CanUseRamps,
    bool CanFollowOntoElevatedSurfaces,
    float FollowSpeed,
    float MaxOwnerElevationGap);

public static class HaulerMobility
{
    public static HaulerMobilityOptions Resolve(InventoryContainer container)
    {
        var profile = string.IsNullOrWhiteSpace(container.HaulerProfile)
            ? HaulerMobilityProfiles.DefaultForContainerType(container.ContainerType)
            : HaulerMobilityProfiles.Normalize(container.HaulerProfile);

        return Resolve(profile);
    }

    public static HaulerMobilityOptions Resolve(string profile) =>
        HaulerMobilityProfiles.Normalize(profile) switch
        {
            HaulerMobilityProfiles.Cart => new(
                CanUseStairs: false,
                CanUseRamps: false,
                CanFollowOntoElevatedSurfaces: false,
                FollowSpeed: 3.4f,
                MaxOwnerElevationGap: 0.45f),
            HaulerMobilityProfiles.ClimbingRam => new(
                CanUseStairs: true,
                CanUseRamps: true,
                CanFollowOntoElevatedSurfaces: true,
                FollowSpeed: 3.6f,
                MaxOwnerElevationGap: 2.5f),
            HaulerMobilityProfiles.PhantomHands => new(
                CanUseStairs: true,
                CanUseRamps: true,
                CanFollowOntoElevatedSurfaces: true,
                FollowSpeed: 4.2f,
                MaxOwnerElevationGap: 3.0f),
            _ => new(
                CanUseStairs: false,
                CanUseRamps: false,
                CanFollowOntoElevatedSurfaces: false,
                FollowSpeed: 4.0f,
                MaxOwnerElevationGap: 0.45f)
        };

    /// <summary>
    /// Stairs and future ramps both change surface Z relative to bare terrain.
    /// When elevated follow is disallowed, refuse the step; when allowed, stairs/ramps share the same path.
    /// </summary>
    public static bool AllowsElevatedSurface(in HaulerMobilityOptions options, bool surfaceIsStairs, bool surfaceIsRamp) =>
        options.CanFollowOntoElevatedSurfaces ||
        (surfaceIsStairs && options.CanUseStairs) ||
        (surfaceIsRamp && options.CanUseRamps);
}
