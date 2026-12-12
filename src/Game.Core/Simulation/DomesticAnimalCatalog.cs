using Game.Core.Models;
using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Domestic livestock on the valley map. Implemented as <see cref="ContainerTypes.PackAnimal"/>
/// rows with livestock <see cref="HaulerMobilityProfiles"/> so follow uses the shared hauler stepper.
/// Lead / hitch with a rope; hitch posts park animals without forking movement code.
/// </summary>
public static class DomesticAnimalCatalog
{
    public const string LeadRopeId = "lead-rope";

    public sealed record DomesticSpecies(
        string HaulerProfile,
        string DisplayName,
        string Description,
        int MaxSlots,
        float MaxWeight,
        int MaxItemBulk,
        float FollowSpeed,
        bool CanUseStairs);

    private static readonly DomesticSpecies[] Species =
    [
        new(HaulerMobilityProfiles.Chicken, "Valley Chicken",
            "Scratching near the grain stands. Lead with a rope; little cargo capacity.",
            MaxSlots: 2, MaxWeight: 8f, MaxItemBulk: 4, FollowSpeed: 3.2f, CanUseStairs: false),
        new(HaulerMobilityProfiles.Sheep, "Valley Sheep",
            "Woolly grazer. Lead with a rope across open ground.",
            MaxSlots: 4, MaxWeight: 40f, MaxItemBulk: 8, FollowSpeed: 3.5f, CanUseStairs: false),
        new(HaulerMobilityProfiles.Goat, "Valley Goat",
            "Curious climber — may follow onto stairs when led.",
            MaxSlots: 6, MaxWeight: 55f, MaxItemBulk: 10, FollowSpeed: 3.8f, CanUseStairs: true),
        new(HaulerMobilityProfiles.Cow, "Valley Cow",
            "Steady milk beast. Slow follow, solid bulk for farm hauling.",
            MaxSlots: 8, MaxWeight: 120f, MaxItemBulk: 16, FollowSpeed: 3.0f, CanUseStairs: false),
        new(HaulerMobilityProfiles.FireSheep, "Fire-Touched Sheep",
            "Wool warm with Fire aura. Lead with a rope — radiates Fire Vital Aura.",
            MaxSlots: 4, MaxWeight: 42f, MaxItemBulk: 8, FollowSpeed: 3.55f, CanUseStairs: false),
        new(HaulerMobilityProfiles.LifeGoat, "Life-Touched Goat",
            "Verdant climber steeped in Life Madra. May take stairs when led.",
            MaxSlots: 6, MaxWeight: 58f, MaxItemBulk: 10, FollowSpeed: 3.9f, CanUseStairs: true),
        new(HaulerMobilityProfiles.WaterChicken, "Water-Touched Chicken",
            "Damp feathers and Water aura. Tiny cargo — good for learning Lead.",
            MaxSlots: 2, MaxWeight: 9f, MaxItemBulk: 4, FollowSpeed: 3.3f, CanUseStairs: false),
        new(HaulerMobilityProfiles.EarthCow, "Earth-Touched Cow",
            "Heavy Earth-tinged grazer. Slow follow, strong bulk haul.",
            MaxSlots: 8, MaxWeight: 130f, MaxItemBulk: 16, FollowSpeed: 2.9f, CanUseStairs: false)
    ];

    private static readonly Dictionary<string, DomesticSpecies> ByProfile =
        Species.ToDictionary(s => s.HaulerProfile, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<DomesticSpecies> AllSpecies => Species;

    public static DomesticSpecies? GetByProfile(string? haulerProfile) =>
        !string.IsNullOrWhiteSpace(haulerProfile) &&
        ByProfile.TryGetValue(haulerProfile.Trim(), out var def)
            ? def
            : null;

    public static bool IsLivestock(InventoryContainer? container) =>
        container is not null &&
        ContainerTypes.IsMobileWorldContainer(container.ContainerType) &&
        GetByProfile(container.HaulerProfile) is not null;

    public static bool IsLivestockProfile(string? haulerProfile) => GetByProfile(haulerProfile) is not null;

    public static InventoryContainer CreateAnimal(DomesticSpecies species, string zoneId, float x, float y, float z)
    {
        ArgumentNullException.ThrowIfNull(species);
        var now = DateTime.UtcNow;
        return new InventoryContainer
        {
            Id = Guid.NewGuid(),
            OwnerCharacterId = null,
            ContainerType = ContainerTypes.PackAnimal,
            Name = species.DisplayName,
            MaxSlots = species.MaxSlots,
            MaxWeight = species.MaxWeight,
            MaxItemBulk = species.MaxItemBulk,
            IsStealable = true,
            IsPrivate = false,
            IsEquipped = false,
            IsFollowing = false,
            HaulerProfile = species.HaulerProfile,
            ZoneId = zoneId,
            X = x,
            Y = y,
            Z = z,
            UpdatedAt = now
        };
    }

    /// <summary>
    /// Starter livestock near grain / meadow (seeded via <c>StarterDomesticAnimalsSeeded</c>).
    /// </summary>
    public static IReadOnlyList<InventoryContainer> BuildStarterDomesticAnimals(
        string zoneId = "StartingValley_Center")
    {
        var list = new List<InventoryContainer>();

        void Add(DomesticSpecies species, float x, float y)
        {
            var groundZ = TerrainHeightmap.EvaluateBaseZ(zoneId, x, y);
            list.Add(CreateAnimal(species, zoneId, x, y, groundZ));
        }

        var chicken = GetByProfile(HaulerMobilityProfiles.Chicken)!;
        var sheep = GetByProfile(HaulerMobilityProfiles.Sheep)!;
        var goat = GetByProfile(HaulerMobilityProfiles.Goat)!;
        var cow = GetByProfile(HaulerMobilityProfiles.Cow)!;

        // Near grain patches (meadow north of valley center).
        Add(chicken, 6.5f, 12.5f);
        Add(chicken, 7.2f, 11.8f);
        Add(sheep, 3.5f, 11.5f);
        Add(goat, -2.5f, 11.0f);
        Add(cow, 1.0f, 13.5f);
        // Second small cluster near the Life grove / aura trees.
        Add(sheep, -5.5f, -13.5f);
        Add(goat, -0.5f, -12.5f);

        // Aura-touched variants near aspect flora ring.
        Add(GetByProfile(HaulerMobilityProfiles.FireSheep)!, 8.5f, -9.5f);
        Add(GetByProfile(HaulerMobilityProfiles.LifeGoat)!, -3.5f, -14.5f);
        Add(GetByProfile(HaulerMobilityProfiles.WaterChicken)!, 9.2f, -11.5f);
        Add(GetByProfile(HaulerMobilityProfiles.EarthCow)!, 5.5f, -10.5f);

        return list;
    }

    /// <summary>Starter hitch posts near the farm cluster (seeded with sacred flora / hitch flag).</summary>
    public static IReadOnlyList<WorldTile> BuildStarterHitchPosts(string zoneId = "StartingValley_Center")
    {
        var list = new List<WorldTile>();
        var now = DateTime.UtcNow;

        void Add(int x, int y)
        {
            var maxHp = WorldTileTypes.GetDefaultMaxHealth(WorldTileTypes.HitchPost);
            var groundZ = TerrainHeightmap.EvaluateBaseZ(zoneId, x + 0.5f, y + 0.5f);
            var placeZ = WorldTileTypes.SnapZ(
                WorldTileTypes.ResolveGroundedPropZ(WorldTileTypes.HitchPost, 0f, groundZ));
            list.Add(new WorldTile
            {
                Id = Guid.NewGuid(),
                ZoneId = zoneId,
                TileX = x,
                TileY = y,
                Z = placeZ,
                TileType = WorldTileTypes.HitchPost,
                Health = maxHp,
                MaxHealth = maxHp,
                UpdatedAt = now
            });
        }

        Add(5, 11);
        Add(2, 12);
        Add(-4, -13);

        return list;
    }
}
