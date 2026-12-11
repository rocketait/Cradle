using Game.Core.Models;
using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Multi-container inventory simulation partial of <see cref="TickEngine"/>:
/// manages SQL-hydrated item definitions, personal containers (Hands, Pockets, Backpack, Soulspace),
/// 3D world containers (Chest, Cart, Pack Animal), proximity &amp; stage availability, Soulspace privacy,
/// Hands carry encumbrance, consumable use, and Cart/Pack Animal following.
/// </summary>
public sealed partial class TickEngine
{
    private const float NearbyWorldContainerListRadius = 12.0f;

    private readonly Dictionary<string, ItemDefinition> _itemCatalog = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Guid, List<InventoryContainer>> _personalContainers = new();
    private readonly Dictionary<Guid, InventoryContainer> _worldContainers = new();
    private readonly HashSet<Guid> _dirtyContainerIds = new();

    private void InitializeDefaultInventoryCatalog()
    {
        foreach (var def in InventoryRules.BuildStarterItemDefinitions())
        {
            _itemCatalog[def.Id] = def.Clone();
        }
    }

    public void LoadItemCatalog(IEnumerable<ItemDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        lock (_simLock)
        {
            _itemCatalog.Clear();
            foreach (var def in definitions)
            {
                if (!string.IsNullOrWhiteSpace(def.Id))
                {
                    _itemCatalog[def.Id] = def.Clone();
                }
            }
        }
    }

    public IReadOnlyList<ItemDefinition> GetItemCatalog()
    {
        lock (_simLock)
        {
            return _itemCatalog.Values
                .OrderBy(i => i.Bulk)
                .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .Select(i => i.Clone())
                .ToArray();
        }
    }

    public void LoadWorldContainers(IEnumerable<InventoryContainer> containers)
    {
        ArgumentNullException.ThrowIfNull(containers);
        lock (_simLock)
        {
            foreach (var old in _worldContainers.Values)
            {
                if (ContainerTypes.IsGroundItem(old.ContainerType))
                {
                    _auraField.RemoveSource(old.Id);
                }
            }

            _worldContainers.Clear();
            foreach (var c in containers)
            {
                var copy = c.Clone();
                _worldContainers[copy.Id] = copy;
                SyncGroundItemAuraLocked(copy);
            }
        }
    }

    public InventoryContainer UpsertWorldContainer(InventoryContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        lock (_simLock)
        {
            var copy = container.Clone();
            _worldContainers[copy.Id] = copy;
            SyncGroundItemAuraLocked(copy);
            return copy.Clone();
        }
    }

    public bool RemoveWorldContainer(Guid containerId)
    {
        lock (_simLock)
        {
            _dirtyContainerIds.Remove(containerId);
            if (_worldContainers.TryGetValue(containerId, out var existing) &&
                ContainerTypes.IsGroundItem(existing.ContainerType))
            {
                _auraField.RemoveSource(containerId);
            }
            return _worldContainers.Remove(containerId);
        }
    }

    public void LoadPersonalContainers(Guid characterId, IEnumerable<InventoryContainer> containers)
    {
        ArgumentNullException.ThrowIfNull(containers);
        lock (_simLock)
        {
            _personalContainers[characterId] = containers.Select(c => c.Clone()).ToList();
        }
    }

    /// <summary>
    /// Drains any containers whose position or contents changed during simulation ticks
    /// (such as Carts/Pack Animals following their owner) so <c>GameLoop</c> persists them to SQL.
    /// </summary>
    public IReadOnlyList<InventoryContainer> DrainDirtyContainers()
    {
        lock (_simLock)
        {
            if (_dirtyContainerIds.Count == 0)
            {
                return Array.Empty<InventoryContainer>();
            }

            var results = new List<InventoryContainer>(_dirtyContainerIds.Count);
            foreach (var id in _dirtyContainerIds)
            {
                if (_worldContainers.TryGetValue(id, out var world))
                {
                    results.Add(world.Clone());
                    continue;
                }

                foreach (var list in _personalContainers.Values)
                {
                    var match = list.FirstOrDefault(c => c.Id == id);
                    if (match is not null)
                    {
                        results.Add(match.Clone());
                        break;
                    }
                }
            }

            _dirtyContainerIds.Clear();
            return results;
        }
    }

    /// <summary>
    /// Builds the full live multi-container inventory snapshot for the connected player,
    /// including personal containers (Hands, Pockets, Backpack, Soulspace) and nearby world containers.
    /// </summary>
    public CharacterInventorySnapshot? GetCharacterInventory(string connectionId)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            return null;
        }

        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return null;
            }

            return BuildInventorySnapshotLocked(player);
        }
    }

    /// <summary>
    /// Returns public (non-private) containers for inspecting another player or world container.
    /// Soulspace is STRICTLY excluded so nobody can ever view or steal its contents.
    /// </summary>
    public IReadOnlyList<InventoryContainerView> InspectPublicContainersForCharacter(
        Guid targetCharacterId,
        Guid viewerCharacterId)
    {
        lock (_simLock)
        {
            var containers = EnsurePersonalContainersLocked(targetCharacterId);
            var views = new List<InventoryContainerView>();
            foreach (var c in containers)
            {
                if (!InventoryRules.CanViewerInspectContainer(c, viewerCharacterId))
                {
                    continue;
                }

                views.Add(BuildContainerViewLocked(c, isAvailable: false, unavailableReason: "Inspect only", distance: null));
            }
            return views;
        }
    }

    /// <summary>
    /// Moves <paramref name="quantity"/> of an item from <paramref name="sourceContainerId"/>
    /// to <paramref name="destContainerId"/>, enforcing container availability, Soulspace privacy,
    /// item bulk limits, weight caps, and slot capacity.
    /// </summary>
    public bool TryTransferItem(
        string connectionId,
        Guid sourceContainerId,
        Guid itemId,
        Guid destContainerId,
        int quantity,
        out InventoryActionResult result,
        out IReadOnlyList<InventoryContainer> modifiedContainers)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                result = new InventoryActionResult(false, "No active character session.", null);
                modifiedContainers = Array.Empty<InventoryContainer>();
                return false;
            }

            if (sourceContainerId == destContainerId)
            {
                result = new InventoryActionResult(false, "Source and destination containers are the same.", BuildInventorySnapshotLocked(player));
                modifiedContainers = Array.Empty<InventoryContainer>();
                return false;
            }

            var ch = player.Character;
            var source = FindAccessibleContainerRecordLocked(ch.Id, sourceContainerId);
            var dest = FindAccessibleContainerRecordLocked(ch.Id, destContainerId);

            if (source is null)
            {
                result = new InventoryActionResult(false, "Source container not found or not accessible.", BuildInventorySnapshotLocked(player));
                modifiedContainers = Array.Empty<InventoryContainer>();
                return false;
            }

            if (dest is null)
            {
                result = new InventoryActionResult(false, "Destination container not found or not accessible.", BuildInventorySnapshotLocked(player));
                modifiedContainers = Array.Empty<InventoryContainer>();
                return false;
            }

            if (ContainerTypes.IsGroundItem(source.ContainerType))
            {
                result = new InventoryActionResult(false, "Use Pick Up to collect placed items from the ground.", BuildInventorySnapshotLocked(player));
                modifiedContainers = Array.Empty<InventoryContainer>();
                return false;
            }

            if (ContainerTypes.IsGroundItem(dest.ContainerType))
            {
                result = new InventoryActionResult(false, "Use the Drop / Place button to place items on the ground.", BuildInventorySnapshotLocked(player));
                modifiedContainers = Array.Empty<InventoryContainer>();
                return false;
            }

            if (!InventoryRules.CanViewerInspectContainer(source, ch.Id) ||
                !InventoryRules.CanViewerInspectContainer(dest, ch.Id))
            {
                result = new InventoryActionResult(false, "You cannot access another Sacred Artist's Soulspace.", BuildInventorySnapshotLocked(player));
                modifiedContainers = Array.Empty<InventoryContainer>();
                return false;
            }

            var isBurned = player.BurnSecondsRemaining > 0f;
            var isKo = player.RespawnSecondsRemaining > 0f;

            var (srcOk, srcReason, _) = InventoryRules.EvaluateAvailability(source, ch, isBurned, isKo);
            if (!srcOk)
            {
                result = new InventoryActionResult(false, $"{source.Name}: {srcReason}.", BuildInventorySnapshotLocked(player));
                modifiedContainers = Array.Empty<InventoryContainer>();
                return false;
            }

            var (dstOk, dstReason, _) = InventoryRules.EvaluateAvailability(dest, ch, isBurned, isKo);
            if (!dstOk)
            {
                result = new InventoryActionResult(false, $"{dest.Name}: {dstReason}.", BuildInventorySnapshotLocked(player));
                modifiedContainers = Array.Empty<InventoryContainer>();
                return false;
            }

            var item = source.Items.FirstOrDefault(i => i.Id == itemId);
            if (item is null)
            {
                result = new InventoryActionResult(false, "Item no longer exists in that container.", BuildInventorySnapshotLocked(player));
                modifiedContainers = Array.Empty<InventoryContainer>();
                return false;
            }

            if (!_itemCatalog.TryGetValue(item.ItemDefinitionId, out var def))
            {
                result = new InventoryActionResult(false, $"Unknown item definition '{item.ItemDefinitionId}'.", BuildInventorySnapshotLocked(player));
                modifiedContainers = Array.Empty<InventoryContainer>();
                return false;
            }

            var moveQty = quantity <= 0 ? item.Quantity : Math.Min(quantity, item.Quantity);
            var (canPlace, err) = InventoryRules.ValidateCanPlaceItem(dest, def, moveQty, _itemCatalog);
            if (!canPlace)
            {
                result = new InventoryActionResult(false, err ?? "Cannot move item into destination.", BuildInventorySnapshotLocked(player));
                modifiedContainers = Array.Empty<InventoryContainer>();
                return false;
            }

            // Deduct from source
            item.Quantity -= moveQty;
            if (item.Quantity <= 0)
            {
                source.Items.Remove(item);
                ReindexSlots(source);
            }

            // Deposit into destination (stacking where possible)
            AddItemToContainerLocked(dest, def, moveQty);

            var now = DateTime.UtcNow;
            source.UpdatedAt = now;
            dest.UpdatedAt = now;

            modifiedContainers = [source.Clone(), dest.Clone()];
            result = new InventoryActionResult(
                true,
                $"Moved {moveQty}× {def.Name} from {source.Name} to {dest.Name}.",
                BuildInventorySnapshotLocked(player));
            return true;
        }
    }

    /// <summary>
    /// Consumes 1 unit of a consumable item (e.g. Orus Fruit, Healing Salve, Spirit Water Flask)
    /// from an available container, restoring Health and/or active core Madra.
    /// </summary>
    public bool TryUseItem(
        string connectionId,
        Guid containerId,
        Guid itemId,
        out InventoryActionResult result,
        out InventoryContainer? modifiedContainer)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                result = new InventoryActionResult(false, "No active character session.", null);
                modifiedContainer = null;
                return false;
            }

            var ch = player.Character;
            var container = FindAccessibleContainerRecordLocked(ch.Id, containerId);
            if (container is null)
            {
                result = new InventoryActionResult(false, "Container not found.", BuildInventorySnapshotLocked(player));
                modifiedContainer = null;
                return false;
            }

            var (avail, reason, _) = InventoryRules.EvaluateAvailability(
                container, ch, player.BurnSecondsRemaining > 0f, player.RespawnSecondsRemaining > 0f);
            if (!avail)
            {
                result = new InventoryActionResult(false, $"{container.Name}: {reason}.", BuildInventorySnapshotLocked(player));
                modifiedContainer = null;
                return false;
            }

            var item = container.Items.FirstOrDefault(i => i.Id == itemId);
            if (item is null || !_itemCatalog.TryGetValue(item.ItemDefinitionId, out var def))
            {
                result = new InventoryActionResult(false, "Item not found.", BuildInventorySnapshotLocked(player));
                modifiedContainer = null;
                return false;
            }

            if (ResourceDropRules.IsRepairMaterial(def.Id))
            {
                return TryUseRepairMaterialLocked(player, container, item, def, out result, out modifiedContainer);
            }

            if (def.HealHealth <= 0f && def.RestoreMadra <= 0f)
            {
                result = new InventoryActionResult(false, $"{def.Name} is not a consumable item.", BuildInventorySnapshotLocked(player));
                modifiedContainer = null;
                return false;
            }

            var effects = new List<string>(2);
            if (def.HealHealth > 0f)
            {
                var before = ch.Health;
                ch.Health = MathF.Min(ch.MaxHealth, MathF.Round(ch.Health + def.HealHealth, 1));
                var healed = MathF.Round(ch.Health - before, 1);
                effects.Add($"+{healed:0.#} HP");
            }

            if (def.RestoreMadra > 0f)
            {
                var core = ch.EnsureActiveCore();
                var before = core.MadraCurrent;
                core.MadraCurrent = MathF.Min(core.MadraMax, MathF.Round(core.MadraCurrent + def.RestoreMadra, 1));
                var gained = MathF.Round(core.MadraCurrent - before, 1);
                UpdateSwingFatigueResets(core);
                ch.SyncMirrorsFromActiveCore();
                effects.Add($"+{gained:0.#} Madra");
            }

            item.Quantity -= 1;
            if (item.Quantity <= 0)
            {
                container.Items.Remove(item);
                ReindexSlots(container);
            }

            var now = DateTime.UtcNow;
            container.UpdatedAt = now;
            ch.LastSeenAt = now;
            player.IsDirtyForPersistence = true;

            modifiedContainer = container.Clone();
            result = new InventoryActionResult(
                true,
                $"Used {def.Name} ({string.Join(", ", effects)}).",
                BuildInventorySnapshotLocked(player));
            return true;
        }
    }

    /// <summary>
    /// Toggles whether a wearable container (like Backpack) is currently equipped or set down.
    /// Setting a Backpack down makes it temporarily unavailable until re-equipped.
    /// </summary>
    public bool TryToggleContainerEquip(
        string connectionId,
        Guid containerId,
        out InventoryActionResult result,
        out InventoryContainer? modifiedContainer)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                result = new InventoryActionResult(false, "No active character session.", null);
                modifiedContainer = null;
                return false;
            }

            var ch = player.Character;
            if (player.RespawnSecondsRemaining > 0f)
            {
                result = new InventoryActionResult(false, "Cannot adjust gear while knocked out.", BuildInventorySnapshotLocked(player));
                modifiedContainer = null;
                return false;
            }

            var personal = EnsurePersonalContainersLocked(ch.Id);
            var container = personal.FirstOrDefault(c => c.Id == containerId);
            if (container is null || !string.Equals(container.ContainerType, ContainerTypes.Backpack, StringComparison.OrdinalIgnoreCase))
            {
                result = new InventoryActionResult(false, "Only wearable containers like Backpack can be equipped or set down.", BuildInventorySnapshotLocked(player));
                modifiedContainer = null;
                return false;
            }

            container.IsEquipped = !container.IsEquipped;
            container.UpdatedAt = DateTime.UtcNow;
            modifiedContainer = container.Clone();

            var msg = container.IsEquipped
                ? $"Equipped {container.Name} — contents are now accessible."
                : $"Set down {container.Name} — contents are unavailable until re-equipped.";
            result = new InventoryActionResult(true, msg, BuildInventorySnapshotLocked(player));
            return true;
        }
    }

    /// <summary>
    /// Toggles Hitch / Follow vs. Park on a nearby Cart or Pack Animal so it trails behind you
    /// across open ground (staying parked outside stairs/buildings).
    /// </summary>
    public bool TryToggleContainerFollow(
        string connectionId,
        Guid containerId,
        out InventoryActionResult result,
        out InventoryContainer? modifiedContainer)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                result = new InventoryActionResult(false, "No active character session.", null);
                modifiedContainer = null;
                return false;
            }

            var ch = player.Character;
            if (!_worldContainers.TryGetValue(containerId, out var container) ||
                !ContainerTypes.IsMobileWorldContainer(container.ContainerType))
            {
                result = new InventoryActionResult(false, "Only Carts and Pack Animals can follow you.", BuildInventorySnapshotLocked(player));
                modifiedContainer = null;
                return false;
            }

            // Parking is allowed even if slightly further away if it's currently following you;
            // hitching requires standing within reach.
            if (!container.IsFollowing)
            {
                var (avail, reason, _) = InventoryRules.EvaluateAvailability(
                    container, ch, player.BurnSecondsRemaining > 0f, player.RespawnSecondsRemaining > 0f);
                if (!avail)
                {
                    result = new InventoryActionResult(false, $"Cannot hitch {container.Name}: {reason}.", BuildInventorySnapshotLocked(player));
                    modifiedContainer = null;
                    return false;
                }

                container.IsFollowing = true;
                container.OwnerCharacterId = ch.Id;
            }
            else
            {
                container.IsFollowing = false;
            }

            container.UpdatedAt = DateTime.UtcNow;
            modifiedContainer = container.Clone();

            var msg = container.IsFollowing
                ? $"{container.Name} is now following you."
                : $"Parked {container.Name} at ({container.X:F1}, {container.Y:F1}).";
            result = new InventoryActionResult(true, msg, BuildInventorySnapshotLocked(player));
            return true;
        }
    }

    /// <summary>
    /// Drops or places <paramref name="quantity"/> of an item from an accessible container onto the 3D world
    /// right in front of the player at their current elevation Z. If the item radiates Vital Aura
    /// (e.g. Ancient Sword Rack, Blackflame Brazier, Ember Hearthstone), it immediately spawns a live
    /// dynamic Vital Aura source at that exact elevation!
    /// </summary>
    public bool TryDropItem(
        string connectionId,
        Guid sourceContainerId,
        Guid itemId,
        int quantity,
        out InventoryActionResult result,
        out InventoryContainer? modifiedSource,
        out InventoryContainer? createdGroundItem)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                result = new InventoryActionResult(false, "No active character session.", null);
                modifiedSource = null;
                createdGroundItem = null;
                return false;
            }

            var ch = player.Character;
            var source = FindAccessibleContainerRecordLocked(ch.Id, sourceContainerId);
            if (source is null)
            {
                result = new InventoryActionResult(false, "Source container not found.", BuildInventorySnapshotLocked(player));
                modifiedSource = null;
                createdGroundItem = null;
                return false;
            }

            if (ContainerTypes.IsGroundItem(source.ContainerType))
            {
                result = new InventoryActionResult(false, "That item is already placed on the ground.", BuildInventorySnapshotLocked(player));
                modifiedSource = null;
                createdGroundItem = null;
                return false;
            }

            if (!InventoryRules.CanViewerInspectContainer(source, ch.Id))
            {
                result = new InventoryActionResult(false, "You cannot drop items from another Sacred Artist's Soulspace.", BuildInventorySnapshotLocked(player));
                modifiedSource = null;
                createdGroundItem = null;
                return false;
            }

            var (avail, reason, _) = InventoryRules.EvaluateAvailability(
                source, ch, player.BurnSecondsRemaining > 0f, player.RespawnSecondsRemaining > 0f);
            if (!avail)
            {
                result = new InventoryActionResult(false, $"{source.Name}: {reason}.", BuildInventorySnapshotLocked(player));
                modifiedSource = null;
                createdGroundItem = null;
                return false;
            }

            var item = source.Items.FirstOrDefault(i => i.Id == itemId);
            if (item is null || !_itemCatalog.TryGetValue(item.ItemDefinitionId, out var def))
            {
                result = new InventoryActionResult(false, "Item not found in container.", BuildInventorySnapshotLocked(player));
                modifiedSource = null;
                createdGroundItem = null;
                return false;
            }

            var dropQty = quantity <= 0 ? item.Quantity : Math.Min(quantity, item.Quantity);
            item.Quantity -= dropQty;
            if (item.Quantity <= 0)
            {
                source.Items.Remove(item);
                ReindexSlots(source);
            }

            var dirLen = MathF.Sqrt(player.FacingX * player.FacingX + player.FacingY * player.FacingY);
            var fx = dirLen > 0.001f ? player.FacingX / dirLen : 0f;
            var fy = dirLen > 0.001f ? player.FacingY / dirLen : 1f;
            var targetX = ch.X + fx * 0.95f;
            var targetY = ch.Y + fy * 0.95f;
            var (placeX, placeY, placeZ) = _worldMap.ResolveMovement(ch.ZoneId, ch.X, ch.Y, ch.Z, targetX, targetY);

            var now = DateTime.UtcNow;
            source.UpdatedAt = now;

            var groundId = Guid.NewGuid();
            var groundContainer = new InventoryContainer
            {
                Id = groundId,
                OwnerCharacterId = null,
                ContainerType = ContainerTypes.GroundItem,
                Name = def.Name,
                MaxSlots = 1,
                MaxWeight = MathF.Max(50f, def.Weight * Math.Max(1, def.MaxStack) + 10f),
                MaxItemBulk = 30,
                IsStealable = true,
                IsPrivate = false,
                IsEquipped = false,
                IsFollowing = false,
                ZoneId = ch.ZoneId,
                X = MathF.Round(placeX, 2),
                Y = MathF.Round(placeY, 2),
                Z = MathF.Round(placeZ, 2),
                UpdatedAt = now,
                Items =
                [
                    new InventoryItem
                    {
                        Id = Guid.NewGuid(),
                        ContainerId = groundId,
                        ItemDefinitionId = def.Id,
                        Quantity = dropQty,
                        SlotIndex = 0,
                        UpdatedAt = now
                    }
                ]
            };

            _worldContainers[groundContainer.Id] = groundContainer;
            SyncGroundItemAuraLocked(groundContainer);

            modifiedSource = source.Clone();
            createdGroundItem = groundContainer.Clone();

            var verb = def.Bulk >= 11 || string.Equals(def.Category, "Relic", StringComparison.OrdinalIgnoreCase)
                ? "Placed"
                : "Dropped";
            var auraNote = !string.IsNullOrWhiteSpace(def.EmittedAuraAspect) && def.EmittedAuraStrength > 0f && AuraAspects.IsValidWorldAura(def.EmittedAuraAspect)
                ? $" (now radiating {def.EmittedAuraAspect} Vital Aura!)"
                : "";
            result = new InventoryActionResult(
                true,
                $"{verb} {dropQty}× {def.Name} at ({placeX:F1}, {placeY:F1}, Z:{placeZ:F1}){auraNote}.",
                BuildInventorySnapshotLocked(player));
            return true;
        }
    }

    /// <summary>
    /// Picks up a placed/dropped <see cref="ContainerTypes.GroundItem"/> within reach into either
    /// <paramref name="preferredDestContainerId"/> or the best-fitting available personal container,
    /// removing its dynamic Vital Aura source if it was radiating aura.
    /// </summary>
    public bool TryPickupGroundItem(
        string connectionId,
        Guid groundContainerId,
        Guid? preferredDestContainerId,
        out InventoryActionResult result,
        out InventoryContainer? modifiedDest,
        out bool deletedGroundContainer)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                result = new InventoryActionResult(false, "No active character session.", null);
                modifiedDest = null;
                deletedGroundContainer = false;
                return false;
            }

            var ch = player.Character;
            if (!_worldContainers.TryGetValue(groundContainerId, out var ground) ||
                !ContainerTypes.IsGroundItem(ground.ContainerType))
            {
                result = new InventoryActionResult(false, "Placed item is no longer there.", BuildInventorySnapshotLocked(player));
                modifiedDest = null;
                deletedGroundContainer = false;
                return false;
            }

            var isBurned = player.BurnSecondsRemaining > 0f;
            var isKo = player.RespawnSecondsRemaining > 0f;
            var (groundAvail, groundReason, _) = InventoryRules.EvaluateAvailability(ground, ch, isBurned, isKo);
            if (!groundAvail)
            {
                result = new InventoryActionResult(false, $"Cannot pick up {ground.Name}: {groundReason}.", BuildInventorySnapshotLocked(player));
                modifiedDest = null;
                deletedGroundContainer = false;
                return false;
            }

            var groundItem = ground.Items.FirstOrDefault();
            if (groundItem is null || !_itemCatalog.TryGetValue(groundItem.ItemDefinitionId, out var def))
            {
                _worldContainers.Remove(groundContainerId);
                _auraField.RemoveSource(groundContainerId);
                deletedGroundContainer = true;
                modifiedDest = null;
                result = new InventoryActionResult(false, "Item stack was empty.", BuildInventorySnapshotLocked(player));
                return false;
            }

            InventoryContainer? dest = null;
            string? lastErr = null;

            if (preferredDestContainerId.HasValue)
            {
                var candidate = FindAccessibleContainerRecordLocked(ch.Id, preferredDestContainerId.Value);
                if (candidate is null || ContainerTypes.IsGroundItem(candidate.ContainerType))
                {
                    result = new InventoryActionResult(false, "Destination container not found.", BuildInventorySnapshotLocked(player));
                    modifiedDest = null;
                    deletedGroundContainer = false;
                    return false;
                }

                var (dAvail, dReason, _) = InventoryRules.EvaluateAvailability(candidate, ch, isBurned, isKo);
                if (!dAvail)
                {
                    result = new InventoryActionResult(false, $"{candidate.Name}: {dReason}.", BuildInventorySnapshotLocked(player));
                    modifiedDest = null;
                    deletedGroundContainer = false;
                    return false;
                }

                var (canPlace, err) = InventoryRules.ValidateCanPlaceItem(candidate, def, groundItem.Quantity, _itemCatalog);
                if (!canPlace)
                {
                    result = new InventoryActionResult(false, err ?? "Cannot fit item in destination.", BuildInventorySnapshotLocked(player));
                    modifiedDest = null;
                    deletedGroundContainer = false;
                    return false;
                }

                dest = candidate;
            }
            else
            {
                var personal = EnsurePersonalContainersLocked(ch.Id);
                string[] order = def.Bulk <= 2
                    ? [ContainerTypes.Pockets, ContainerTypes.Backpack, ContainerTypes.Hands, ContainerTypes.Soulspace]
                    : def.Bulk <= 10
                        ? [ContainerTypes.Backpack, ContainerTypes.Hands, ContainerTypes.Soulspace]
                        : [ContainerTypes.Hands];

                foreach (var type in order)
                {
                    var candidate = personal.FirstOrDefault(c =>
                        string.Equals(c.ContainerType, type, StringComparison.OrdinalIgnoreCase));
                    if (candidate is null) continue;

                    var (dAvail, _, _) = InventoryRules.EvaluateAvailability(candidate, ch, isBurned, isKo);
                    if (!dAvail) continue;

                    var (canPlace, err) = InventoryRules.ValidateCanPlaceItem(candidate, def, groundItem.Quantity, _itemCatalog);
                    if (canPlace)
                    {
                        dest = candidate;
                        break;
                    }
                    lastErr = err;
                }
            }

            if (dest is null)
            {
                result = new InventoryActionResult(
                    false,
                    lastErr ?? $"No available personal storage can hold {def.Name} ({def.SizeCategory}, Bulk {def.Bulk}). Free up Hands or bring a Cart/Chest closer!",
                    BuildInventorySnapshotLocked(player));
                modifiedDest = null;
                deletedGroundContainer = false;
                return false;
            }

            var pickedQty = groundItem.Quantity;
            AddItemToContainerLocked(dest, def, pickedQty);
            dest.UpdatedAt = DateTime.UtcNow;

            _worldContainers.Remove(groundContainerId);
            _dirtyContainerIds.Remove(groundContainerId);
            _auraField.RemoveSource(groundContainerId);

            modifiedDest = dest.Clone();
            deletedGroundContainer = true;

            result = new InventoryActionResult(
                true,
                $"Picked up {pickedQty}× {def.Name} into {dest.Name}.",
                BuildInventorySnapshotLocked(player));
            return true;
        }
    }

    private void SyncGroundItemAuraLocked(InventoryContainer container)
    {
        if (!ContainerTypes.IsGroundItem(container.ContainerType))
        {
            return;
        }

        var item = container.Items.FirstOrDefault();
        if (item is null ||
            !_itemCatalog.TryGetValue(item.ItemDefinitionId, out var def) ||
            string.IsNullOrWhiteSpace(def.EmittedAuraAspect) ||
            def.EmittedAuraStrength <= 0f ||
            !AuraAspects.IsValidWorldAura(def.EmittedAuraAspect))
        {
            _auraField.RemoveSource(container.Id);
            return;
        }

        var zoneId = string.IsNullOrWhiteSpace(container.ZoneId) ? "StartingValley_Center" : container.ZoneId;
        var relativeZ = container.Z - _worldMap.GetTerrainHeight(zoneId, container.X, container.Y);
        var stackBoost = 1f + MathF.Min(1.5f, MathF.Log2(Math.Max(1, item.Quantity)) * 0.25f);
        var strength = def.EmittedAuraStrength * stackBoost;

        var dynamicSource = new WorldAuraSource
        {
            Id = container.Id,
            ZoneId = zoneId,
            Name = def.Name,
            SourceKind = "PlacedItem",
            X = container.X,
            Y = container.Y,
            Z = relativeZ,
            Aspect = AuraAspects.Normalize(def.EmittedAuraAspect),
            PeakDensity = Math.Clamp(0.45f + strength * 0.65f, 0.45f, 3.0f),
            PeakAmount = Math.Clamp(180f + strength * 190f, 120f, 1200f),
            Radius = Math.Clamp(3.0f + strength * 1.6f, 2.5f, 8.5f),
            RegenPerSecond = Math.Clamp(0.6f + strength * 1.4f, 0.4f, 8.0f),
            IsActive = true,
            UpdatedAt = DateTime.UtcNow
        };

        _auraField.UpsertSource(dynamicSource);
    }

    /// <summary>
    /// Admin helper: grants <paramref name="quantity"/> of <paramref name="itemDefinitionId"/> into
    /// the best-fitting available container owned by <paramref name="characterId"/> (or an explicit container ID).
    /// </summary>
    public bool TryGrantItemToCharacter(
        Guid characterId,
        string itemDefinitionId,
        int quantity,
        Guid? explicitContainerId,
        out string message,
        out InventoryContainer? modifiedContainer)
    {
        lock (_simLock)
        {
            if (!_itemCatalog.TryGetValue(itemDefinitionId, out var def))
            {
                message = $"Unknown item '{itemDefinitionId}'.";
                modifiedContainer = null;
                return false;
            }

            var qty = Math.Clamp(quantity, 1, Math.Max(1, def.MaxStack * 4));
            InventoryContainer? target = null;

            if (explicitContainerId.HasValue)
            {
                target = FindAccessibleContainerRecordLocked(characterId, explicitContainerId.Value);
            }
            else
            {
                var personal = EnsurePersonalContainersLocked(characterId);
                // Prefer Pockets for small items, Backpack for medium items, Hands for large/huge items.
                string[] preferredOrder = def.Bulk <= 2
                    ? [ContainerTypes.Pockets, ContainerTypes.Backpack, ContainerTypes.Hands]
                    : def.Bulk <= 10
                        ? [ContainerTypes.Backpack, ContainerTypes.Hands, ContainerTypes.Soulspace]
                        : [ContainerTypes.Hands];

                foreach (var type in preferredOrder)
                {
                    var candidate = personal.FirstOrDefault(c =>
                        string.Equals(c.ContainerType, type, StringComparison.OrdinalIgnoreCase));
                    if (candidate is not null &&
                        InventoryRules.ValidateCanPlaceItem(candidate, def, qty, _itemCatalog).CanPlace)
                    {
                        target = candidate;
                        break;
                    }
                }
            }

            if (target is null)
            {
                message = $"No personal container on this character has room/bulk capacity for {qty}× {def.Name} (Bulk {def.Bulk}, {def.Weight * qty:F1} kg).";
                modifiedContainer = null;
                return false;
            }

            var (ok, err) = InventoryRules.ValidateCanPlaceItem(target, def, qty, _itemCatalog);
            if (!ok)
            {
                message = err ?? "Cannot grant item into container.";
                modifiedContainer = null;
                return false;
            }

            AddItemToContainerLocked(target, def, qty);
            target.UpdatedAt = DateTime.UtcNow;
            modifiedContainer = target.Clone();
            message = $"Granted {qty}× {def.Name} into {target.Name}.";
            return true;
        }
    }

    private void StepFollowingContainersLocked(float dt)
    {
        if (_worldContainers.Count == 0 || _players.Count == 0)
        {
            return;
        }

        foreach (var container in _worldContainers.Values)
        {
            if (!container.IsFollowing ||
                !container.OwnerCharacterId.HasValue ||
                !ContainerTypes.IsMobileWorldContainer(container.ContainerType))
            {
                continue;
            }

            SimulatedPlayer? owner = null;
            foreach (var p in _players.Values)
            {
                if (p.Character.Id == container.OwnerCharacterId.Value)
                {
                    owner = p;
                    break;
                }
            }

            if (owner is null ||
                owner.RespawnSecondsRemaining > 0f ||
                !string.Equals(owner.Character.ZoneId, container.ZoneId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var ch = owner.Character;
            var dx = ch.X - container.X;
            var dy = ch.Y - container.Y;
            var dist = MathF.Sqrt(dx * dx + dy * dy);
            if (dist <= 1.75f || dist > 18.0f)
            {
                continue;
            }

            // Carts & Pack Animals cannot climb elevated stairs/upper building floors (wait outside!).
            var ownerGroundZ = _worldMap.GetTerrainHeight(ch.ZoneId, ch.X, ch.Y);
            if (MathF.Abs(ch.Z - ownerGroundZ) > 0.45f && dist <= 4.5f)
            {
                continue;
            }

            var baseSpeed = string.Equals(container.ContainerType, ContainerTypes.PackAnimal, StringComparison.OrdinalIgnoreCase)
                ? 4.0f
                : 3.4f;
            var stepDist = MathF.Min(dist - 1.55f, baseSpeed * _tuning.MoveSpeedMultiplier * dt);
            if (stepDist <= 0.001f)
            {
                continue;
            }

            var targetX = container.X + (dx / dist) * stepDist;
            var targetY = container.Y + (dy / dist) * stepDist;
            var (resolvedX, resolvedY, resolvedZ) = _worldMap.ResolveMovement(
                container.ZoneId!,
                container.X,
                container.Y,
                container.Z,
                targetX,
                targetY);

            // Prevent Carts/Pack Animals from climbing stairs or elevated floors.
            var resolvedGroundZ = _worldMap.GetTerrainHeight(container.ZoneId!, resolvedX, resolvedY);
            if (MathF.Abs(resolvedZ - resolvedGroundZ) > 0.35f)
            {
                continue;
            }

            if (MathF.Abs(resolvedX - container.X) > 0.002f || MathF.Abs(resolvedY - container.Y) > 0.002f)
            {
                container.X = MathF.Round(resolvedX, 3);
                container.Y = MathF.Round(resolvedY, 3);
                container.Z = MathF.Round(resolvedZ, 3);
                container.UpdatedAt = DateTime.UtcNow;
                _dirtyContainerIds.Add(container.Id);
            }
        }
    }

    private float GetHandsEncumbranceMultiplierLocked(Guid characterId)
    {
        if (!_personalContainers.TryGetValue(characterId, out var containers))
        {
            return 1.0f;
        }

        var hands = containers.FirstOrDefault(c =>
            string.Equals(c.ContainerType, ContainerTypes.Hands, StringComparison.OrdinalIgnoreCase));
        if (hands is null || hands.Items.Count == 0)
        {
            return 1.0f;
        }

        var weight = InventoryRules.ComputeTotalWeight(hands, _itemCatalog);
        return InventoryRules.ComputeHandsEncumbranceMultiplier(weight);
    }

    private IReadOnlyList<WorldContainerSnapshot> GetVisibleWorldContainersLocked(SimulatedPlayer viewer, int chunkRadius)
    {
        if (_worldContainers.Count == 0)
        {
            return Array.Empty<WorldContainerSnapshot>();
        }

        var results = new List<WorldContainerSnapshot>();
        var zoneId = viewer.Character.ZoneId;

        foreach (var c in _worldContainers.Values)
        {
            if (c.IsPrivate || !string.Equals(c.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var chunk = ChunkCoord.FromPosition(c.X, c.Y);
            if (!chunk.IsWithinNeighborhood(viewer.CurrentChunk, chunkRadius))
            {
                continue;
            }

            ItemDefinition? groundDef = null;
            int groundQty = 0;
            if (ContainerTypes.IsGroundItem(c.ContainerType) && c.Items.Count > 0)
            {
                var first = c.Items[0];
                groundQty = first.Quantity;
                _itemCatalog.TryGetValue(first.ItemDefinitionId, out groundDef);
            }

            results.Add(new WorldContainerSnapshot(
                ContainerId: c.Id,
                ContainerType: c.ContainerType,
                Name: c.Name,
                OwnerCharacterId: c.OwnerCharacterId,
                X: MathF.Round(c.X, 2),
                Y: MathF.Round(c.Y, 2),
                Z: MathF.Round(c.Z, 2),
                ItemCount: c.Items.Count,
                MaxSlots: c.MaxSlots,
                IsFollowing: c.IsFollowing,
                ItemDefinitionId: groundDef?.Id,
                IconGlyph: groundDef?.IconGlyph,
                ColorHex: groundDef?.ColorHex,
                Quantity: groundQty,
                EmittedAuraAspect: groundDef?.EmittedAuraAspect));
        }

        return results;
    }

    private List<InventoryContainer> EnsurePersonalContainersLocked(Guid characterId)
    {
        if (!_personalContainers.TryGetValue(characterId, out var list) || list.Count == 0)
        {
            list = InventoryRules.BuildDefaultPersonalContainers(characterId, includeStarterItems: false).ToList();
            _personalContainers[characterId] = list;
        }

        return list;
    }

    private InventoryContainer? FindAccessibleContainerRecordLocked(Guid characterId, Guid containerId)
    {
        var personal = EnsurePersonalContainersLocked(characterId);
        var owned = personal.FirstOrDefault(c => c.Id == containerId);
        if (owned is not null)
        {
            return owned;
        }

        if (_worldContainers.TryGetValue(containerId, out var world))
        {
            return world;
        }

        return null;
    }

    private CharacterInventorySnapshot BuildInventorySnapshotLocked(SimulatedPlayer player)
    {
        var ch = player.Character;
        var isBurned = player.BurnSecondsRemaining > 0f;
        var isKo = player.RespawnSecondsRemaining > 0f;
        var personal = EnsurePersonalContainersLocked(ch.Id);
        var views = new List<InventoryContainerView>(personal.Count + 4);

        foreach (var c in personal)
        {
            var (avail, reason, dist) = InventoryRules.EvaluateAvailability(c, ch, isBurned, isKo);
            views.Add(BuildContainerViewLocked(c, avail, reason, dist));
        }

        // Include nearby world containers (Chest, Cart, Pack Animal) within 12 tiles (available when <= 3.5 tiles).
        var nearbyWorld = _worldContainers.Values
            .Where(c => !c.IsPrivate && string.Equals(c.ZoneId, ch.ZoneId, StringComparison.OrdinalIgnoreCase))
            .Select(c =>
            {
                var dx = c.X - ch.X;
                var dy = c.Y - ch.Y;
                var dist = MathF.Sqrt(dx * dx + dy * dy);
                return (Container: c, Distance: dist);
            })
            .Where(x => x.Distance <= NearbyWorldContainerListRadius || (x.Container.IsFollowing && x.Container.OwnerCharacterId == ch.Id))
            .OrderBy(x => x.Distance)
            .ToList();

        foreach (var (worldContainer, _) in nearbyWorld)
        {
            var (avail, reason, dist) = InventoryRules.EvaluateAvailability(worldContainer, ch, isBurned, isKo);
            views.Add(BuildContainerViewLocked(worldContainer, avail, reason, dist));
        }

        return new CharacterInventorySnapshot(
            CharacterId: ch.Id,
            HandsEncumbranceMultiplier: GetHandsEncumbranceMultiplierLocked(ch.Id),
            Containers: views);
    }

    private InventoryContainerView BuildContainerViewLocked(
        InventoryContainer container,
        bool isAvailable,
        string? unavailableReason,
        float? distance)
    {
        var items = new List<InventoryItemView>(container.Items.Count);
        float totalWeight = 0f;

        foreach (var item in container.Items.OrderBy(i => i.SlotIndex))
        {
            if (!_itemCatalog.TryGetValue(item.ItemDefinitionId, out var def))
            {
                continue;
            }

            var itemTotalWeight = MathF.Round(def.Weight * item.Quantity, 2);
            totalWeight += itemTotalWeight;
            items.Add(new InventoryItemView(
                ItemId: item.Id,
                ItemDefinitionId: def.Id,
                Name: def.Name,
                Description: def.Description,
                Category: def.Category,
                SizeCategory: def.SizeCategory,
                Bulk: def.Bulk,
                UnitWeight: def.Weight,
                TotalWeight: itemTotalWeight,
                Quantity: item.Quantity,
                MaxStack: def.MaxStack,
                SlotIndex: item.SlotIndex,
                HealHealth: def.HealHealth,
                RestoreMadra: def.RestoreMadra,
                EmittedAuraAspect: def.EmittedAuraAspect,
                IconGlyph: def.IconGlyph,
                ColorHex: def.ColorHex));
        }

        return new InventoryContainerView(
            ContainerId: container.Id,
            ContainerType: container.ContainerType,
            Name: container.Name,
            IsWorldContainer: ContainerTypes.IsWorldContainer(container.ContainerType),
            IsAvailable: isAvailable,
            UnavailableReason: unavailableReason,
            IsPrivate: container.IsPrivate,
            IsStealable: container.IsStealable,
            IsEquipped: container.IsEquipped,
            IsFollowing: container.IsFollowing,
            UsedSlots: items.Count,
            MaxSlots: container.MaxSlots,
            CurrentWeight: MathF.Round(totalWeight, 2),
            MaxWeight: container.MaxWeight,
            MaxItemBulk: container.MaxItemBulk,
            Distance: distance,
            Items: items);
    }

    private static void AddItemToContainerLocked(InventoryContainer destination, ItemDefinition def, int quantity)
    {
        var remaining = quantity;
        var maxStack = Math.Max(1, def.MaxStack);
        var now = DateTime.UtcNow;

        if (maxStack > 1)
        {
            foreach (var existing in destination.Items.OrderBy(i => i.SlotIndex))
            {
                if (string.Equals(existing.ItemDefinitionId, def.Id, StringComparison.OrdinalIgnoreCase) &&
                    existing.Quantity < maxStack)
                {
                    var take = Math.Min(maxStack - existing.Quantity, remaining);
                    existing.Quantity += take;
                    existing.UpdatedAt = now;
                    remaining -= take;
                    if (remaining <= 0)
                    {
                        return;
                    }
                }
            }
        }

        while (remaining > 0)
        {
            var chunk = Math.Min(maxStack, remaining);
            destination.Items.Add(new InventoryItem
            {
                Id = Guid.NewGuid(),
                ContainerId = destination.Id,
                ItemDefinitionId = def.Id,
                Quantity = chunk,
                SlotIndex = destination.Items.Count,
                UpdatedAt = now
            });
            remaining -= chunk;
        }
    }

    private static void ReindexSlots(InventoryContainer container)
    {
        var ordered = container.Items.OrderBy(i => i.SlotIndex).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].SlotIndex = i;
        }
    }

    /// <summary>
    /// Spends one matching material from the player's bags to mend a specific damaged structure in reach.
    /// </summary>
    public bool TryRepairStructure(
        string connectionId,
        int tileX,
        int tileY,
        float z,
        out InventoryActionResult result,
        out InventoryContainer? modifiedContainer,
        out WorldTile? repairedTile)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                result = new InventoryActionResult(false, "No active character session.", null);
                modifiedContainer = null;
                repairedTile = null;
                return false;
            }

            var snappedZ = WorldTileTypes.SnapZ(z);
            var nearby = _worldMap.GetTilesInRadius(
                player.Character.ZoneId,
                tileX + 0.5f,
                tileY + 0.5f,
                snappedZ,
                0.2f,
                0.2f);
            var tile = nearby.FirstOrDefault(t =>
                t.TileX == tileX &&
                t.TileY == tileY &&
                MathF.Abs(t.Z - snappedZ) < 0.02f);
            if (tile is null)
            {
                result = new InventoryActionResult(false, "Nothing there to repair.", BuildInventorySnapshotLocked(player));
                modifiedContainer = null;
                repairedTile = null;
                return false;
            }

            var materialId = ResourceDropRules.MaterialForStructure(tile.TileType);
            if (materialId is null)
            {
                result = new InventoryActionResult(false, "Trees, rocks, and bushes are harvested, not repaired.", BuildInventorySnapshotLocked(player));
                modifiedContainer = null;
                repairedTile = null;
                return false;
            }

            return TryApplyRepairLocked(
                player,
                tile,
                materialId,
                preferredContainer: null,
                preferredItem: null,
                out result,
                out modifiedContainer,
                out repairedTile);
        }
    }

    private bool TryUseRepairMaterialLocked(
        SimulatedPlayer player,
        InventoryContainer container,
        InventoryItem item,
        ItemDefinition def,
        out InventoryActionResult result,
        out InventoryContainer? modifiedContainer)
    {
        var ch = player.Character;
        WorldTile? best = null;
        var bestDist = float.MaxValue;
        foreach (var tile in _worldMap.GetTilesInRadius(
            ch.ZoneId,
            ch.X,
            ch.Y,
            ch.Z,
            InventoryRules.WorldContainerReachDistance,
            InventoryRules.WorldContainerMaxVerticalDelta))
        {
            if (!ResourceDropRules.CanRepair(tile.TileType, def.Id) || tile.Health >= tile.MaxHealth - 0.05f)
            {
                continue;
            }

            var dx = (tile.TileX + 0.5f) - ch.X;
            var dy = (tile.TileY + 0.5f) - ch.Y;
            var dist = dx * dx + dy * dy;
            if (dist < bestDist)
            {
                bestDist = dist;
                best = tile;
            }
        }

        if (best is null)
        {
            var kind = string.Equals(def.Id, ResourceDropRules.RoughStoneId, StringComparison.OrdinalIgnoreCase)
                ? "stone"
                : "wooden";
            result = new InventoryActionResult(
                false,
                $"No damaged {kind} structure within reach.",
                BuildInventorySnapshotLocked(player));
            modifiedContainer = null;
            return false;
        }

        return TryApplyRepairLocked(player, best, def.Id, container, item, out result, out modifiedContainer, out _);
    }

    private bool TryApplyRepairLocked(
        SimulatedPlayer player,
        WorldTile tile,
        string materialId,
        InventoryContainer? preferredContainer,
        InventoryItem? preferredItem,
        out InventoryActionResult result,
        out InventoryContainer? modifiedContainer,
        out WorldTile? repairedTile)
    {
        var ch = player.Character;
        if (player.RespawnSecondsRemaining > 0f)
        {
            result = new InventoryActionResult(false, "Cannot repair while knocked out.", BuildInventorySnapshotLocked(player));
            modifiedContainer = null;
            repairedTile = null;
            return false;
        }

        if (tile.Health >= tile.MaxHealth - 0.05f)
        {
            result = new InventoryActionResult(false, "That structure is already in good repair.", BuildInventorySnapshotLocked(player));
            modifiedContainer = null;
            repairedTile = null;
            return false;
        }

        if (!IsWithinRepairReach(ch, tile))
        {
            result = new InventoryActionResult(false, "Move closer to repair that.", BuildInventorySnapshotLocked(player));
            modifiedContainer = null;
            repairedTile = null;
            return false;
        }

        InventoryContainer? source = preferredContainer;
        InventoryItem? stack = preferredItem;
        if (source is null || stack is null ||
            !string.Equals(stack.ItemDefinitionId, materialId, StringComparison.OrdinalIgnoreCase) ||
            stack.Quantity <= 0 ||
            !source.Items.Contains(stack))
        {
            var found = FindRepairStackLocked(player, materialId);
            if (found is null)
            {
                var name = _itemCatalog.TryGetValue(materialId, out var missing) ? missing.Name : materialId;
                result = new InventoryActionResult(false, $"You need {name} to repair that.", BuildInventorySnapshotLocked(player));
                modifiedContainer = null;
                repairedTile = null;
                return false;
            }

            source = found.Value.Container;
            stack = found.Value.Item;
        }

        if (!_worldMap.TryRestoreTileHealth(tile.ZoneId, tile.TileX, tile.TileY, tile.Z, ResourceDropRules.RepairHealthPerItem, out repairedTile) ||
            repairedTile is null)
        {
            result = new InventoryActionResult(false, "That structure is already in good repair.", BuildInventorySnapshotLocked(player));
            modifiedContainer = null;
            repairedTile = null;
            return false;
        }

        _dirtyUpsertedTiles.Add(repairedTile);
        ConsumeOneLocked(source, stack);
        ch.LastSeenAt = DateTime.UtcNow;
        player.IsDirtyForPersistence = true;

        var materialName = _itemCatalog.TryGetValue(materialId, out var usedDef) ? usedDef.Name : materialId;
        modifiedContainer = source.Clone();
        result = new InventoryActionResult(
            true,
            $"Used 1× {materialName} to repair the {tile.TileType} ({MathF.Round(repairedTile.Health, 0):0}/{MathF.Round(repairedTile.MaxHealth, 0):0} HP).",
            BuildInventorySnapshotLocked(player));
        return true;
    }

    private (InventoryContainer Container, InventoryItem Item)? FindRepairStackLocked(SimulatedPlayer player, string materialId)
    {
        var personal = EnsurePersonalContainersLocked(player.Character.Id);
        foreach (var container in personal)
        {
            var (avail, _, _) = InventoryRules.EvaluateAvailability(
                container,
                player.Character,
                player.BurnSecondsRemaining > 0f,
                player.RespawnSecondsRemaining > 0f);
            if (!avail)
            {
                continue;
            }

            var stack = container.Items.FirstOrDefault(i =>
                string.Equals(i.ItemDefinitionId, materialId, StringComparison.OrdinalIgnoreCase) &&
                i.Quantity > 0);
            if (stack is not null)
            {
                return (container, stack);
            }
        }

        return null;
    }

    private static bool IsWithinRepairReach(PlayerCharacter ch, WorldTile tile)
    {
        var dx = (tile.TileX + 0.5f) - ch.X;
        var dy = (tile.TileY + 0.5f) - ch.Y;
        if (dx * dx + dy * dy > InventoryRules.WorldContainerReachDistance * InventoryRules.WorldContainerReachDistance)
        {
            return false;
        }

        return MathF.Abs(ch.Z - tile.Z) <= InventoryRules.WorldContainerMaxVerticalDelta;
    }

    private void ConsumeOneLocked(InventoryContainer container, InventoryItem item)
    {
        item.Quantity -= 1;
        if (item.Quantity <= 0)
        {
            container.Items.Remove(item);
            ReindexSlots(container);
        }

        container.UpdatedAt = DateTime.UtcNow;
        _dirtyContainerIds.Add(container.Id);
    }

    private void SpawnDestructionLootLocked(WorldTile destroyed)
    {
        var drops = ResourceDropRules.GetDrops(destroyed.TileType, destroyed.TileX, destroyed.TileY);
        var offset = 0;
        foreach (var drop in drops)
        {
            var x = destroyed.TileX + 0.45f + offset * 0.35f;
            var y = destroyed.TileY + 0.55f;
            SpawnGroundStackLocked(destroyed.ZoneId, x, y, destroyed.Z, drop.ItemId, drop.Quantity);
            offset++;
        }
    }

    private void SpawnGroundStackLocked(string zoneId, float x, float y, float z, string itemId, int quantity)
    {
        if (quantity <= 0 || !_itemCatalog.TryGetValue(itemId, out var def))
        {
            return;
        }

        var remaining = quantity;
        var snappedZ = MathF.Round(z, 2);
        foreach (var existing in _worldContainers.Values)
        {
            if (!ContainerTypes.IsGroundItem(existing.ContainerType) ||
                !string.Equals(existing.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var dx = existing.X - x;
            var dy = existing.Y - y;
            if (dx * dx + dy * dy > 0.45f * 0.45f || MathF.Abs(existing.Z - snappedZ) > 0.4f)
            {
                continue;
            }

            var stack = existing.Items.Count == 1 ? existing.Items[0] : null;
            if (stack is null || !string.Equals(stack.ItemDefinitionId, def.Id, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var room = Math.Max(1, def.MaxStack) - stack.Quantity;
            if (room <= 0)
            {
                continue;
            }

            var take = Math.Min(room, remaining);
            stack.Quantity += take;
            stack.UpdatedAt = DateTime.UtcNow;
            existing.UpdatedAt = DateTime.UtcNow;
            existing.Name = def.Name;
            _dirtyContainerIds.Add(existing.Id);
            remaining -= take;
            if (remaining <= 0)
            {
                return;
            }
        }

        if (remaining <= 0)
        {
            return;
        }

        var now = DateTime.UtcNow;
        var groundId = Guid.NewGuid();
        var ground = new InventoryContainer
        {
            Id = groundId,
            OwnerCharacterId = null,
            ContainerType = ContainerTypes.GroundItem,
            Name = def.Name,
            MaxSlots = 1,
            MaxWeight = MathF.Max(50f, def.Weight * Math.Max(1, def.MaxStack) + 10f),
            MaxItemBulk = 30,
            IsStealable = true,
            IsPrivate = false,
            IsEquipped = false,
            IsFollowing = false,
            ZoneId = zoneId,
            X = MathF.Round(x, 2),
            Y = MathF.Round(y, 2),
            Z = snappedZ,
            UpdatedAt = now,
            Items =
            [
                new InventoryItem
                {
                    Id = Guid.NewGuid(),
                    ContainerId = groundId,
                    ItemDefinitionId = def.Id,
                    Quantity = remaining,
                    SlotIndex = 0,
                    UpdatedAt = now
                }
            ]
        };

        _worldContainers[ground.Id] = ground;
        _dirtyContainerIds.Add(ground.Id);
        SyncGroundItemAuraLocked(ground);
    }
}
