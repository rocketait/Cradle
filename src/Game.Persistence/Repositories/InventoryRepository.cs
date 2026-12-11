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

        var addedAny = false;
        foreach (var def in definitions)
        {
            if (string.IsNullOrWhiteSpace(def.Id) || existingIds.Contains(def.Id))
            {
                continue;
            }

            db.ItemDefinitions.Add(def.Clone());
            existingIds.Add(def.Id);
            addedAny = true;
        }

        if (addedAny)
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        return addedAny;
    }

    public async Task<IReadOnlyList<InventoryContainer>> EnsurePersonalContainersAsync(
        Guid characterId,
        bool includeStarterItems = true,
        CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var existing = await db.InventoryContainers
            .Include(c => c.Items)
            .Where(c => c.OwnerCharacterId == characterId &&
                        (c.ContainerType == ContainerTypes.Hands ||
                         c.ContainerType == ContainerTypes.Pockets ||
                         c.ContainerType == ContainerTypes.Backpack ||
                         c.ContainerType == ContainerTypes.Soulspace))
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
        var containers = await db.InventoryContainers
            .AsNoTracking()
            .Include(c => c.Items)
            .Where(c => c.OwnerCharacterId == characterId &&
                        (c.ContainerType == ContainerTypes.Hands ||
                         c.ContainerType == ContainerTypes.Pockets ||
                         c.ContainerType == ContainerTypes.Backpack ||
                         c.ContainerType == ContainerTypes.Soulspace))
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
                        c.ContainerType == ContainerTypes.GroundItem);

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
            _ => 9
        };

        return containers
            .OrderBy(c => OrderOf(c.ContainerType))
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
