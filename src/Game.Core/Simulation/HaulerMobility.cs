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

    // Domestic livestock (PackAnimal rows) — follow via shared stepper; rope Lead/Hitch for control.
    public const string Chicken = "Chicken";
    public const string Sheep = "Sheep";
    public const string Goat = "Goat";
    public const string Cow = "Cow";
    // Aura-touched livestock variants (radiate aspect Vital Aura while in the world).
    public const string FireSheep = "FireSheep";
    public const string LifeGoat = "LifeGoat";
    public const string WaterChicken = "WaterChicken";
    public const string EarthCow = "EarthCow";

    /// <summary>Soulsmith construct companion — follows, carries, and harries foes.</summary>
    public const string SoulConstructHound = "SoulConstructHound";
    /// <summary>Tamed sacred Wind Fox companion.</summary>
    public const string TamedWindFox = "TamedWindFox";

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
            HaulerMobilityProfiles.Chicken => new(
                CanUseStairs: false,
                CanUseRamps: false,
                CanFollowOntoElevatedSurfaces: false,
                FollowSpeed: 3.2f,
                MaxOwnerElevationGap: 0.45f),
            HaulerMobilityProfiles.Sheep => new(
                CanUseStairs: false,
                CanUseRamps: false,
                CanFollowOntoElevatedSurfaces: false,
                FollowSpeed: 3.5f,
                MaxOwnerElevationGap: 0.45f),
            HaulerMobilityProfiles.Goat => new(
                CanUseStairs: true,
                CanUseRamps: false,
                CanFollowOntoElevatedSurfaces: true,
                FollowSpeed: 3.8f,
                MaxOwnerElevationGap: 1.6f),
            HaulerMobilityProfiles.Cow => new(
                CanUseStairs: false,
                CanUseRamps: false,
                CanFollowOntoElevatedSurfaces: false,
                FollowSpeed: 3.0f,
                MaxOwnerElevationGap: 0.45f),
            HaulerMobilityProfiles.FireSheep => new(
                CanUseStairs: false,
                CanUseRamps: false,
                CanFollowOntoElevatedSurfaces: false,
                FollowSpeed: 3.55f,
                MaxOwnerElevationGap: 0.45f),
            HaulerMobilityProfiles.LifeGoat => new(
                CanUseStairs: true,
                CanUseRamps: false,
                CanFollowOntoElevatedSurfaces: true,
                FollowSpeed: 3.9f,
                MaxOwnerElevationGap: 1.6f),
            HaulerMobilityProfiles.WaterChicken => new(
                CanUseStairs: false,
                CanUseRamps: false,
                CanFollowOntoElevatedSurfaces: false,
                FollowSpeed: 3.3f,
                MaxOwnerElevationGap: 0.45f),
            HaulerMobilityProfiles.EarthCow => new(
                CanUseStairs: false,
                CanUseRamps: false,
                CanFollowOntoElevatedSurfaces: false,
                FollowSpeed: 2.9f,
                MaxOwnerElevationGap: 0.45f),
            HaulerMobilityProfiles.SoulConstructHound => new(
                CanUseStairs: true,
                CanUseRamps: true,
                CanFollowOntoElevatedSurfaces: true,
                FollowSpeed: 4.0f,
                MaxOwnerElevationGap: 2.2f),
            HaulerMobilityProfiles.TamedWindFox => new(
                CanUseStairs: true,
                CanUseRamps: true,
                CanFollowOntoElevatedSurfaces: true,
                FollowSpeed: 4.4f,
                MaxOwnerElevationGap: 2.8f),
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
