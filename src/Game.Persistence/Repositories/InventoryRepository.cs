using Game.Core.Models;
using Game.Core.Repositories;
using Game.Core.Simulation;
using Microsoft.EntityFrameworkCore;

namespace Game.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IInventoryRepository"/> backing SQL item definitions,
/// personal/world storage containers, and item stacks.
/// </summary>
public sealed class InventoryRepository : IInventoryRepository
{
    private readonly IDbContextFactory<GameDbContext> _dbContextFactory;

    public InventoryRepository(IDbContextFactory<GameDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<IReadOnlyList<ItemDefinition>> GetAllItemDefinitionsAsync(CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.ItemDefinitions
            .AsNoTracking()
            .OrderBy(i => i.Bulk)
            .ThenBy(i => i.Name)
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<bool> SeedItemDefinitionsIfEmptyAsync(
        IEnumerable<ItemDefinition> definitions,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(definitions);

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var existingIds = await db.ItemDefinitions
            .AsNoTracking()
            .Select(d => d.Id)
            .ToHashSetAsync(StringComparer.OrdinalIgnoreCase, ct)
            .ConfigureAwait(false);

        var changed = false;
        var starterById = definitions
            .Where(d => !string.IsNullOrWhiteSpace(d.Id))
            .GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var previouslyExistingIds = existingIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var newlyInsertedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var def in starterById.Values)
        {
            if (!existingIds.Contains(def.Id))
            {
                db.ItemDefinitions.Add(def.Clone());
                existingIds.Add(def.Id);
                newlyInsertedIds.Add(def.Id);
                changed = true;
            }
        }

        // Backfill columns added after a row was first seeded (ActionsJson, EquipSlot) without
        // overwriting values someone has already tuned in SQL.
        var patchIds = starterById.Values
            .Where(d => previouslyExistingIds.Contains(d.Id) &&
                        (!string.IsNullOrWhiteSpace(d.ActionsJson) || !string.IsNullOrWhiteSpace(d.EquipSlot)))
            .Select(d => d.Id)
            .ToList();

        if (patchIds.Count > 0)
        {
            var existingRows = await db.ItemDefinitions
                .Where(d => patchIds.Contains(d.Id))
                .ToListAsync(ct)
                .ConfigureAwait(false);

            foreach (var existing in existingRows)
            {
                if (!starterById.TryGetValue(existing.Id, out var starter))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(starter.ActionsJson) && string.IsNullOrWhiteSpace(existing.ActionsJson))
                {
                    existing.ActionsJson = starter.ActionsJson;
                    if (!string.IsNullOrWhiteSpace(starter.Description) &&
                        existing.Description.Length < starter.Description.Length)
                    {
                        existing.Description = starter.Description;
                    }

                    changed = true;
                }
                else if (!string.IsNullOrWhiteSpace(starter.ActionsJson) &&
                         ShouldRefreshStarterToolActions(existing.Id, existing.ActionsJson, starter.ActionsJson))
                {
                    // Evolve shovel/hammer starter kits (Raise, Build) without wiping custom SQL edits
                    // that diverge entirely from the starter catalog shape.
                    existing.ActionsJson = starter.ActionsJson;
                    if (!string.IsNullOrWhiteSpace(starter.Description))
                    {
                        existing.Description = starter.Description;
                    }

                    changed = true;
                }

                if (!string.IsNullOrWhiteSpace(starter.EquipSlot) && string.IsNullOrWhiteSpace(existing.EquipSlot))
                {
                    existing.EquipSlot = starter.EquipSlot;
                    changed = true;
                }
            }
        }

        // One-time: when the Iron Hammer catalog row is first inserted, tuck one into each
        // existing Backpack that doesn't already own one so live characters can equip Repair.
        // Insert item rows only — do not mutate container Version (optimistic concurrency).
        if (newlyInsertedIds.Contains(ResourceDropRules.IronHammerId))
        {
            var backpackIds = await db.InventoryContainers
                .AsNoTracking()
                .Where(c => c.ContainerType == ContainerTypes.Backpack)
                .Select(c => c.Id)
                .ToListAsync(ct)
                .ConfigureAwait(false);

            if (backpackIds.Count > 0)
            {
                var alreadyHasHammer = (await db.InventoryItems
                    .AsNoTracking()
                    .Where(i => backpackIds.Contains(i.ContainerId) &&
                                i.ItemDefinitionId == ResourceDropRules.IronHammerId)
                    .Select(i => i.ContainerId)
                    .ToListAsync(ct)
                    .ConfigureAwait(false))
                    .ToHashSet();

                var slotCounts = await db.InventoryItems
                    .AsNoTracking()
                    .Where(i => backpackIds.Contains(i.ContainerId))
                    .GroupBy(i => i.ContainerId)
                    .Select(g => new { ContainerId = g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.ContainerId, x => x.Count, ct)
                    .ConfigureAwait(false);

                var now = DateTime.UtcNow;
                foreach (var packId in backpackIds)
                {
                    if (alreadyHasHammer.Contains(packId))
                    {
                        continue;
                    }

                    slotCounts.TryGetValue(packId, out var slot);
                    db.InventoryItems.Add(new InventoryItem
                    {
                        Id = Guid.NewGuid(),
                        ContainerId = packId,
                        ItemDefinitionId = ResourceDropRules.IronHammerId,
                        Quantity = 1,
                        SlotIndex = slot,
                        UpdatedAt = now
                    });
                    changed = true;
                }
            }
        }

        if (changed)
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        return changed;
    }

    public async Task<IReadOnlyList<InventoryContainer>> EnsurePersonalContainersAsync(
        Guid characterId,
        bool includeStarterItems = true,
        CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var personalTypes = ContainerTypes.PersonalTypes.ToArray();
        var existing = await db.InventoryContainers
            .Include(c => c.Items)
            .Where(c => c.OwnerCharacterId == characterId && personalTypes.Contains(c.ContainerType))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var existingTypes = existing
            .Select(c => c.ContainerType)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var isBrandNew = existing.Count == 0;
        var defaults = InventoryRules.BuildDefaultPersonalContainers(
            characterId,
            includeStarterItems: includeStarterItems && isBrandNew);

        var addedAny = false;
        foreach (var defContainer in defaults)
        {
            if (existingTypes.Contains(defContainer.ContainerType))
            {
                continue;
            }

            db.InventoryContainers.Add(defContainer);
            existing.Add(defContainer);
            addedAny = true;
        }

        if (addedAny)
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        return OrderPersonalContainers(existing.Select(c => c.Clone()));
    }

    public async Task<IReadOnlyList<InventoryContainer>> GetPersonalContainersAsync(
        Guid characterId,
        CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var personalTypes = ContainerTypes.PersonalTypes.ToArray();
        var containers = await db.InventoryContainers
            .AsNoTracking()
            .Include(c => c.Items)
            .Where(c => c.OwnerCharacterId == characterId && personalTypes.Contains(c.ContainerType))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return OrderPersonalContainers(containers.Select(c => c.Clone()));
    }

    public async Task<IReadOnlyList<InventoryContainer>> GetWorldContainersAsync(
        string? zoneId = null,
        CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var query = db.InventoryContainers
            .AsNoTracking()
            .Include(c => c.Items)
            .Where(c => c.ContainerType == ContainerTypes.WorldChest ||
                        c.ContainerType == ContainerTypes.Cart ||
                        c.ContainerType == ContainerTypes.PackAnimal ||
                        c.ContainerType == ContainerTypes.GroundItem ||
                        c.ContainerType == ContainerTypes.Workbench ||
                        c.ContainerType == ContainerTypes.Sawmill ||
                        c.ContainerType == ContainerTypes.Forge);

        if (!string.IsNullOrWhiteSpace(zoneId))
        {
            var normalized = zoneId.Trim();
            query = query.Where(c => c.ZoneId == normalized);
        }

        var rows = await query
            .OrderBy(c => c.ContainerType)
            .ThenBy(c => c.Name)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return rows.Select(c => c.Clone()).ToArray();
    }

    public async Task<bool> SeedWorldContainersIfEmptyAsync(
        string zoneId,
        IEnumerable<InventoryContainer> containers,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(containers);

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var anyExisting = await db.InventoryContainers
            .AsNoTracking()
            .AnyAsync(c => c.ZoneId == zoneId &&
                           (c.ContainerType == ContainerTypes.WorldChest ||
                            c.ContainerType == ContainerTypes.Cart ||
                            c.ContainerType == ContainerTypes.PackAnimal), ct)
            .ConfigureAwait(false);

        if (anyExisting)
        {
            return false;
        }

        var list = containers.Select(c => c.Clone()).ToList();
        if (list.Count == 0)
        {
            return false;
        }

        db.InventoryContainers.AddRange(list);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Inserts craft stations whose <see cref="ContainerTypes"/> are missing in the zone (idempotent).
    /// </summary>
    public async Task<int> SeedMissingCraftStationsAsync(
        string zoneId,
        IEnumerable<InventoryContainer> stations,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(stations);
        var normalizedZone = zoneId.Trim();

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var existingTypes = await db.InventoryContainers
            .AsNoTracking()
            .Where(c => c.ZoneId == normalizedZone &&
                        (c.ContainerType == ContainerTypes.Workbench ||
                         c.ContainerType == ContainerTypes.Sawmill ||
                         c.ContainerType == ContainerTypes.Forge))
            .Select(c => c.ContainerType)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var existing = existingTypes.ToHashSet(StringComparer.OrdinalIgnoreCase);

        var toAdd = stations
            .Where(s => !string.IsNullOrWhiteSpace(s.ContainerType) && !existing.Contains(s.ContainerType))
            .Select(s => s.Clone())
            .ToList();
        if (toAdd.Count == 0)
        {
            return 0;
        }

        db.InventoryContainers.AddRange(toAdd);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return toAdd.Count;
    }

    public async Task<int> SeedMissingWorldContainersByIdAsync(
        IEnumerable<InventoryContainer> containers,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(containers);
        var list = containers.Select(c => c.Clone()).ToList();
        if (list.Count == 0)
        {
            return 0;
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var ids = list.Select(c => c.Id).ToArray();
        var existingIds = await db.InventoryContainers
            .AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .Select(c => c.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var existing = existingIds.ToHashSet();

        var toAdd = list.Where(c => !existing.Contains(c.Id)).ToList();
        if (toAdd.Count == 0)
        {
            return 0;
        }

        db.InventoryContainers.AddRange(toAdd);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return toAdd.Count;
    }

    public async Task<int> SeedMissingDomesticAnimalsAsync(
        string zoneId,
        IEnumerable<InventoryContainer> animals,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(animals);
        var normalizedZone = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var existingProfiles = await db.InventoryContainers
            .AsNoTracking()
            .Where(c => c.ZoneId == normalizedZone &&
                        c.ContainerType == ContainerTypes.PackAnimal &&
                        c.HaulerProfile != null)
            .Select(c => c.HaulerProfile!)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var existing = existingProfiles.ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Insert every starter animal whose HaulerProfile is not yet present (e.g. both chickens together).
        var missingProfiles = animals
            .Where(a => !string.IsNullOrWhiteSpace(a.HaulerProfile) && !existing.Contains(a.HaulerProfile!))
            .Select(a => a.HaulerProfile!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var batch = animals
            .Where(a => !string.IsNullOrWhiteSpace(a.HaulerProfile) && missingProfiles.Contains(a.HaulerProfile!))
            .Select(a => a.Clone())
            .ToList();

        if (batch.Count == 0)
        {
            return 0;
        }

        db.InventoryContainers.AddRange(batch);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return batch.Count;
    }

    public async Task<int> SeedCraftPlaytestMatsIfNeededAsync(
        string zoneId,
        CancellationToken ct = default)
    {
        var normalizedZone = zoneId.Trim();
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);

        var alreadyHasScrap = await db.InventoryItems
            .AsNoTracking()
            .AnyAsync(
                i => i.ItemDefinitionId == CraftRecipeCatalog.ScrapMetalId &&
                     db.InventoryContainers.Any(c =>
                         c.Id == i.ContainerId &&
                         c.ZoneId == normalizedZone &&
                         (c.ContainerType == ContainerTypes.WorldChest ||
                          c.ContainerType == ContainerTypes.Workbench ||
                          c.ContainerType == ContainerTypes.Sawmill ||
                          c.ContainerType == ContainerTypes.Forge ||
                          c.ContainerType == ContainerTypes.Cart ||
                          c.ContainerType == ContainerTypes.PackAnimal ||
                          c.ContainerType == ContainerTypes.GroundItem)),
                ct)
            .ConfigureAwait(false);

        if (alreadyHasScrap)
        {
            return 0;
        }

        var chest = await db.InventoryContainers
            .Include(c => c.Items)
            .Where(c => c.ZoneId == normalizedZone && c.ContainerType == ContainerTypes.WorldChest)
            .OrderBy(c => c.Name)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        if (chest is null)
        {
            return 0;
        }

        var nextSlot = chest.Items.Count == 0 ? 0 : chest.Items.Max(i => i.SlotIndex) + 1;
        var now = DateTime.UtcNow;
        var stacks = new (string Id, int Qty)[]
        {
            (ResourceDropRules.CutWoodId, 12),
            (ResourceDropRules.PlantFiberId, 10),
            (CraftRecipeCatalog.ScrapMetalId, 6),
            (CraftRecipeCatalog.WoodPlankId, 4)
        };

        var added = 0;
        foreach (var (id, qty) in stacks)
        {
            db.InventoryItems.Add(new InventoryItem
            {
                Id = Guid.NewGuid(),
                ContainerId = chest.Id,
                ItemDefinitionId = id,
                Quantity = qty,
                SlotIndex = nextSlot++,
                UpdatedAt = now
            });
            added++;
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return added;
    }

    public async Task<InventoryContainer> UpsertContainerAsync(
        InventoryContainer container,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(container);
        await SaveContainersAsync([container], ct).ConfigureAwait(false);
        return container.Clone();
    }

    public async Task SaveContainersAsync(
        IEnumerable<InventoryContainer> containers,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(containers);
        var list = containers.ToList();
        if (list.Count == 0)
        {
            return;
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var ids = list.Select(c => c.Id).Distinct().ToList();
        var existingMap = await db.InventoryContainers
            .Include(c => c.Items)
            .Where(c => ids.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct)
            .ConfigureAwait(false);

        var now = DateTime.UtcNow;
        foreach (var incoming in list)
        {
            if (existingMap.TryGetValue(incoming.Id, out var existing))
            {
                existing.OwnerCharacterId = incoming.OwnerCharacterId;
                existing.ContainerType = incoming.ContainerType;
                existing.Name = incoming.Name;
                existing.MaxSlots = incoming.MaxSlots;
                existing.MaxWeight = incoming.MaxWeight;
                existing.MaxItemBulk = incoming.MaxItemBulk;
                existing.IsStealable = incoming.IsStealable;
                existing.IsPrivate = incoming.IsPrivate;
                existing.IsEquipped = incoming.IsEquipped;
                existing.IsFollowing = incoming.IsFollowing;
                existing.ZoneId = incoming.ZoneId;
                existing.X = incoming.X;
                existing.Y = incoming.Y;
                existing.Z = incoming.Z;
                existing.UpdatedAt = now;

                // Synchronize item rows inside this container cleanly.
                var incomingById = incoming.Items.ToDictionary(i => i.Id);
                for (var i = existing.Items.Count - 1; i >= 0; i--)
                {
                    var oldItem = existing.Items[i];
                    if (!incomingById.ContainsKey(oldItem.Id))
                    {
                        db.InventoryItems.Remove(oldItem);
                        existing.Items.RemoveAt(i);
                    }
                }

                var existingItemById = existing.Items.ToDictionary(i => i.Id);
                foreach (var srcItem in incoming.Items)
                {
                    if (existingItemById.TryGetValue(srcItem.Id, out var targetItem))
                    {
                        targetItem.ItemDefinitionId = srcItem.ItemDefinitionId;
                        targetItem.Quantity = srcItem.Quantity;
                        targetItem.SlotIndex = srcItem.SlotIndex;
                        targetItem.UpdatedAt = now;
                    }
                    else
                    {
                        var added = srcItem.Clone();
                        added.ContainerId = existing.Id;
                        added.UpdatedAt = now;
                        db.InventoryItems.Add(added);
                        existing.Items.Add(added);
                    }
                }
            }
            else
            {
                var created = incoming.Clone();
                created.UpdatedAt = now;
                foreach (var item in created.Items)
                {
                    item.ContainerId = created.Id;
                    item.UpdatedAt = now;
                }
                db.InventoryContainers.Add(created);
            }
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task<bool> DeleteContainerAsync(Guid containerId, CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var existing = await db.InventoryContainers
            .FirstOrDefaultAsync(c => c.Id == containerId, ct)
            .ConfigureAwait(false);
        if (existing is null)
        {
            return false;
        }

        db.InventoryContainers.Remove(existing);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return true;
    }

    private static IReadOnlyList<InventoryContainer> OrderPersonalContainers(IEnumerable<InventoryContainer> containers)
    {
        static int OrderOf(string type) => type switch
        {
            ContainerTypes.Hands => 0,
            ContainerTypes.Pockets => 1,
            ContainerTypes.Backpack => 2,
            ContainerTypes.Soulspace => 3,
            ContainerTypes.Equipment => 4,
            _ => 9
        };

        return containers
            .OrderBy(c => OrderOf(c.ContainerType))
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// True when a known starter tool is missing a newly shipped action (shovel Raise, hammer Build).
    /// </summary>
    private static bool ShouldRefreshStarterToolActions(string itemId, string? existingJson, string starterJson)
    {
        if (string.Equals(itemId, "iron-shovel", StringComparison.OrdinalIgnoreCase))
        {
            return !existingJson.Contains("\"raise\"", StringComparison.OrdinalIgnoreCase) &&
                   starterJson.Contains("\"raise\"", StringComparison.OrdinalIgnoreCase);
        }

        if (string.Equals(itemId, ResourceDropRules.IronHammerId, StringComparison.OrdinalIgnoreCase))
        {
            return !existingJson.Contains("\"build\"", StringComparison.OrdinalIgnoreCase) &&
                   starterJson.Contains("\"build\"", StringComparison.OrdinalIgnoreCase);
        }

        if (string.Equals(itemId, ResourceDropRules.WoodenBucketId, StringComparison.OrdinalIgnoreCase))
        {
            return !existingJson.Contains("\"gather-water\"", StringComparison.OrdinalIgnoreCase) &&
                   starterJson.Contains("\"gather-water\"", StringComparison.OrdinalIgnoreCase);
        }

        if (string.Equals(itemId, ResourceDropRules.WoodenBucketWaterId, StringComparison.OrdinalIgnoreCase))
        {
            return !existingJson.Contains("\"douse\"", StringComparison.OrdinalIgnoreCase) &&
                   starterJson.Contains("\"douse\"", StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }
}
