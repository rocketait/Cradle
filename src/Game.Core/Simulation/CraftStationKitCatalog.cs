using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Placeable craft-station kits: craft the kit item, then Place/Drop it to deploy a world station container.
/// </summary>
public static class CraftStationKitCatalog
{
    public const string WorkbenchKitId = "workbench-kit";
    public const string SawmillKitId = "sawmill-kit";
    public const string ForgeKitId = "forge-kit";

    public static readonly IReadOnlyList<string> AllKitIds =
    [
        WorkbenchKitId,
        SawmillKitId,
        ForgeKitId
    ];

    public static bool IsStationKit(string? itemDefinitionId) =>
        !string.IsNullOrWhiteSpace(itemDefinitionId) &&
        AllKitIds.Any(id => string.Equals(id, itemDefinitionId.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Maps a kit item id → world <see cref="ContainerTypes"/> craft station.</summary>
    public static string? ContainerTypeForKit(string? itemDefinitionId)
    {
        if (string.IsNullOrWhiteSpace(itemDefinitionId))
        {
            return null;
        }

        return itemDefinitionId.Trim().ToLowerInvariant() switch
        {
            WorkbenchKitId => ContainerTypes.Workbench,
            SawmillKitId => ContainerTypes.Sawmill,
            ForgeKitId => ContainerTypes.Forge,
            _ => null
        };
    }

    public static string DisplayNameForContainer(string containerType) =>
        containerType switch
        {
            ContainerTypes.Workbench => "Workbench",
            ContainerTypes.Sawmill => "Sawmill",
            ContainerTypes.Forge => "Forge",
            _ => ContainerTypes.GetDefaults(containerType).DefaultName
        };
}
