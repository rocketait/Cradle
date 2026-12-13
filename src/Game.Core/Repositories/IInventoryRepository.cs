using Game.Core.Models;

namespace Game.Core.Repositories;

/// <summary>
/// Storage-agnostic persistence contract for SQL item definitions, personal &amp; world storage containers,
/// and their stored item stacks.
/// </summary>
public interface IInventoryRepository
{
    Task<IReadOnlyList<ItemDefinition>> GetAllItemDefinitionsAsync(CancellationToken ct = default);

    /// <summary>
    /// Inserts missing catalog rows and backfills empty <see cref="ItemDefinition.ActionsJson"/> /
    /// <see cref="ItemDefinition.EquipSlot"/> from starter defs.
    /// </summary>
    Task<bool> SeedItemDefinitionsIfEmptyAsync(IEnumerable<ItemDefinition> definitions, CancellationToken ct = default);

    Task<IReadOnlyList<InventoryContainer>> EnsurePersonalContainersAsync(
        Guid characterId,
        bool includeStarterItems = true,
        CancellationToken ct = default);

    Task<IReadOnlyList<InventoryContainer>> GetPersonalContainersAsync(Guid characterId, CancellationToken ct = default);

    Task<IReadOnlyList<InventoryContainer>> GetWorldContainersAsync(string? zoneId = null, CancellationToken ct = default);

    Task<bool> SeedWorldContainersIfEmptyAsync(string zoneId, IEnumerable<InventoryContainer> containers, CancellationToken ct = default);

    /// <summary>Inserts Workbench/Sawmill/Forge rows missing from the zone. Returns how many were added.</summary>
    Task<int> SeedMissingCraftStationsAsync(string zoneId, IEnumerable<InventoryContainer> stations, CancellationToken ct = default);

    /// <summary>
    /// Inserts world containers whose stable <see cref="InventoryContainer.Id"/> is not yet present
    /// (clan hospitality chests, etc.). Returns how many were added.
    /// </summary>
    Task<int> SeedMissingWorldContainersByIdAsync(
        IEnumerable<InventoryContainer> containers,
        CancellationToken ct = default);

    /// <summary>
    /// Inserts domestic livestock PackAnimal rows whose HaulerProfile is missing from the zone.
    /// </summary>
    Task<int> SeedMissingDomesticAnimalsAsync(
        string zoneId,
        IEnumerable<InventoryContainer> animals,
        CancellationToken ct = default);

    /// <summary>
    /// One-shot playtest feedstock into the zone WorldChest (Cut Wood / Fiber / Scrap / Planks)
    /// when scrap metal is still missing from world storage.
    /// </summary>
    Task<int> SeedCraftPlaytestMatsIfNeededAsync(string zoneId, CancellationToken ct = default);

    Task<InventoryContainer> UpsertContainerAsync(InventoryContainer container, CancellationToken ct = default);

    Task SaveContainersAsync(IEnumerable<InventoryContainer> containers, CancellationToken ct = default);

    Task<bool> DeleteContainerAsync(Guid containerId, CancellationToken ct = default);
}
