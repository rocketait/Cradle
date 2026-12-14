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
    private readonly HashSet<Guid> _pendingDeletedContainerIds = new();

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

    /// <summary>How many of an item the player can currently spend (bags + hitching hauler + reach piles).</summary>
    public int CountItemsInReach(string connectionId, string itemDefinitionId, float? reach = null)
    {
        lock (_simLock)
        {
            return _players.TryGetValue(connectionId, out var player)
                ? InventoryForLocked(player).Count(itemDefinitionId, reach)
                : 0;
        }
    }

    /// <summary>Spend items from the standard search pool (no partial spend on failure).</summary>
    public InventoryOpResult TrySpendItemsInReach(
        string connectionId,
        string itemDefinitionId,
        int quantity,
        float? reach = null)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return InventoryOpResult.Fail("No active character session.");
            }

            return InventoryForLocked(player).TrySpend(itemDefinitionId, quantity, reach);
        }
    }

    /// <summary>Deposit loot into hitching hauler / bags, or a ground pile at the given point.</summary>
    public InventoryOpResult TryDepositItems(
        string connectionId,
        string itemDefinitionId,
        int quantity,
        float dropX,
        float dropY,
        float dropZ)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return InventoryOpResult.Fail("No active character session.");
            }

            return InventoryForLocked(player).TryDeposit(itemDefinitionId, quantity, dropX, dropY, dropZ);
        }
    }

    /// <summary>Creates the standard inventory façade for locked gameplay paths.</summary>
    private IInventoryAccess InventoryForLocked(SimulatedPlayer player) =>
        new PlayerInventoryAccess(this, player);

    public void LoadWorldContainers(IEnumerable<InventoryContainer> containers)
    {
        ArgumentNullException.ThrowIfNull(containers);
        lock (_simLock)
        {
            foreach (var old in _worldContainers.Values)
            {
                if (ContainerTypes.IsGroundItem(old.ContainerType) || DomesticAnimalCatalog.IsLivestock(old))
                {
                    _auraField.RemoveSource(old.Id);
                }
            }

            _worldContainers.Clear();
            foreach (var c in containers)
            {
                var copy = c.Clone();
                PromoteContainerToGlobalLocked(copy);
                _worldContainers[copy.Id] = copy;
                SyncGroundItemAuraLocked(copy);
                SyncLivestockAuraLocked(copy);
            }
        }
    }

    public InventoryContainer UpsertWorldContainer(InventoryContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        lock (_simLock)
        {
            var copy = container.Clone();
            PromoteContainerToGlobalLocked(copy);
            _worldContainers[copy.Id] = copy;
            SyncGroundItemAuraLocked(copy);
            SyncLivestockAuraLocked(copy);
            return copy.Clone();
        }
    }

    public bool RemoveWorldContainer(Guid containerId)
    {
        lock (_simLock)
        {
            _dirtyContainerIds.Remove(containerId);
            if (_worldContainers.TryGetValue(containerId, out var existing) &&
                (ContainerTypes.IsGroundItem(existing.ContainerType) ||
                 DomesticAnimalCatalog.IsLivestock(existing)))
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
    /// Container ids emptied during sim (e.g. dirt piles scooped by Raise) for SQL deletion.
    /// </summary>
    public IReadOnlyList<Guid> DrainDeletedContainerIds()
    {
        lock (_simLock)
        {
            if (_pendingDeletedContainerIds.Count == 0)
            {
                return Array.Empty<Guid>();
            }

            var ids = _pendingDeletedContainerIds.ToArray();
            _pendingDeletedContainerIds.Clear();
            return ids;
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
    /// Visible trade-skill tree for the Skills page (hard-gated nodes stay hidden until parent unlocks them).
    /// </summary>
    public SkillTreeSnapshot? GetSkillTree(string connectionId)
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

            return BuildSkillTreeSnapshotLocked(player.Character);
        }
    }

    /// <summary>
    /// Returns the caller's craft book: soft skill gate + has inputs; discovery recipes stay hidden.
    /// </summary>
    public CraftBookSnapshot? GetCraftBook(string connectionId)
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

            return BuildCraftBookSnapshotLocked(player);
        }
    }

    /// <summary>
    /// Starts a timed mundane craft (or completes instantly for very short casts).
    /// </summary>
    public bool TryCraftRecipe(
        string connectionId,
        string recipeId,
        out InventoryActionResult result)
    {
        result = new InventoryActionResult(false, "No active character session.", null);
        if (string.IsNullOrWhiteSpace(connectionId) || string.IsNullOrWhiteSpace(recipeId))
        {
            return false;
        }

        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                result = new InventoryActionResult(false, "No active character session.", null);
                return false;
            }

            if (player.RespawnSecondsRemaining > 0f)
            {
                result = new InventoryActionResult(false, "You cannot craft while knocked out.", BuildInventorySnapshotLocked(player));
                return false;
            }

            if (player.PendingAction is not null)
            {
                result = new InventoryActionResult(
                    false,
                    $"Already {player.PendingAction.Label}.",
                    BuildInventorySnapshotLocked(player));
                return false;
            }

            var recipe = CraftRecipeCatalog.GetRecipe(recipeId);
            if (recipe is null)
            {
                result = new InventoryActionResult(false, "Unknown recipe.", BuildInventorySnapshotLocked(player));
                return false;
            }

            var discovered = CraftRecipeCatalog.GetDiscoveredRecipeIds(player.Character);
            if (!CraftRecipeCatalog.PassesSkillAndDiscovery(player.Character, recipe, discovered))
            {
                result = new InventoryActionResult(false, "You have not unlocked that recipe.", BuildInventorySnapshotLocked(player));
                return false;
            }

            var inv = InventoryForLocked(player);
            foreach (var input in recipe.Inputs)
            {
                if (!inv.Has(input.ItemDefinitionId, input.Quantity))
                {
                    var label = ResolveItemDisplayNameLocked(input.ItemDefinitionId);
                    result = new InventoryActionResult(
                        false,
                        $"Need {input.Quantity}× {label}.",
                        BuildInventorySnapshotLocked(player));
                    return false;
                }
            }

            var station = FindCraftStationInReachLocked(player.Character, recipe.RequiredStationKind);
            var stationInReach = station is not null;
            if (CraftStationKinds.HardRequiresStation(recipe.RequiredStationKind, recipe.AllowsHandCraft)
                && !stationInReach)
            {
                result = new InventoryActionResult(
                    false,
                    $"Requires a {recipe.RequiredStationKind} nearby.",
                    BuildInventorySnapshotLocked(player));
                return false;
            }

            var duration = ResolveCraftCastSecondsLocked(player.Character, recipe, stationInReach);
            var ch = player.Character;
            var labelCraft = recipe.Name;

            // Station-required crafts stay anchored to the station; hand-crafts follow the player so walking is OK.
            var useStationAnchor = station is not null && !recipe.AllowsHandCraft;
            var anchorX = useStationAnchor ? station!.X : ch.X;
            var anchorY = useStationAnchor ? station!.Y : ch.Y;
            var anchorZ = useStationAnchor ? station!.Z : ch.Z;
            player.PendingAction = new PendingWorldAction
            {
                Kind = PendingActionKind.Craft,
                Label = $"Crafting {labelCraft}",
                TotalSeconds = duration,
                RemainingSeconds = duration,
                ZoneId = ch.ZoneId,
                AnchorX = anchorX,
                AnchorY = anchorY,
                AnchorZ = anchorZ,
                MaxReach = useStationAnchor
                    ? InventoryRules.WorldContainerReachDistance
                    : 1.25f,
                CraftRecipeId = recipe.Id,
                CraftUsedStation = stationInReach,
                CraftQualityBonus = stationInReach ? MathF.Max(0f, recipe.StationQualityBonus) : 0f
            };

            ch.LastSeenAt = DateTime.UtcNow;
            result = new InventoryActionResult(
                true,
                $"{labelCraft}… ({duration:0.0}s)",
                BuildInventorySnapshotLocked(player));
            return true;
        }
    }

    private CraftBookSnapshot BuildCraftBookSnapshotLocked(SimulatedPlayer player)
    {
        var character = player.Character;
        SkillCatalog.EnsurePlayerSkills(character);
        var discovered = CraftRecipeCatalog.GetDiscoveredRecipeIds(character);
        var isAdmin = player.IsAdmin;
        var listing = CraftRecipeCatalog.GetListingRecipes(character, discovered, revealAllForAdmin: isAdmin);
        var inv = InventoryForLocked(player);
        var cards = new List<CraftRecipeSnapshot>();

        foreach (var recipe in listing)
        {
            var hasItems = recipe.Inputs.All(i => inv.Has(i.ItemDefinitionId, i.Quantity));
            var isDiscovered = CraftRecipeCatalog.IsRecipeDiscovered(recipe, discovered);
            var meetsSkill = CraftRecipeCatalog.PassesSoftSkillGate(character, recipe);

            if (!isAdmin && !hasItems)
            {
                // Non-admin item-aware listing: only show what they can make (materials ready).
                continue;
            }

            var binding = SkillCatalog.GetActionBinding(recipe.SkillActionKind);
            var station = FindCraftStationInReachLocked(character, recipe.RequiredStationKind);
            var stationInReach = station is not null;
            string? blocked = null;
            var canAttempt = true;

            if (!isDiscovered)
            {
                canAttempt = false;
                blocked = "Undiscovered recipe.";
            }
            else if (!meetsSkill)
            {
                canAttempt = false;
                blocked = binding is null
                    ? "Skill requirement not met."
                    : $"Requires {binding.PrimarySkillId} {recipe.SoftGateSkillLevel:0.#}+.";
            }
            else if (!hasItems)
            {
                canAttempt = false;
                blocked = "Missing materials.";
            }
            else if (CraftStationKinds.HardRequiresStation(recipe.RequiredStationKind, recipe.AllowsHandCraft)
                && !stationInReach)
            {
                canAttempt = false;
                blocked = $"Requires a {recipe.RequiredStationKind} nearby.";
            }

            cards.Add(new CraftRecipeSnapshot(
                RecipeId: recipe.Id,
                Name: recipe.Name,
                Description: recipe.Description,
                Kind: recipe.Kind,
                SkillActionKind: recipe.SkillActionKind,
                PrimarySkillId: binding?.PrimarySkillId,
                RequiredStationKind: recipe.RequiredStationKind,
                AllowsHandCraft: recipe.AllowsHandCraft,
                StationInReach: stationInReach,
                SoftGateSkillLevel: recipe.SoftGateSkillLevel,
                DefaultCastSeconds: ResolveCraftCastSecondsLocked(character, recipe, stationInReach),
                CanAttempt: canAttempt,
                BlockedReason: blocked,
                Inputs: recipe.Inputs
                    .Select(i => new CraftIngredientSnapshot(
                        i.ItemDefinitionId,
                        ResolveItemDisplayNameLocked(i.ItemDefinitionId),
                        i.Quantity))
                    .ToArray(),
                Outputs: recipe.Outputs
                    .Select(o => new CraftIngredientSnapshot(
                        o.ItemDefinitionId,
                        ResolveItemDisplayNameLocked(o.ItemDefinitionId),
                        o.Quantity))
                    .ToArray(),
                SortOrder: recipe.SortOrder,
                RequiresDiscovery: recipe.RequiresDiscovery,
                IsDiscovered: isDiscovered,
                MeetsSkillGate: meetsSkill,
                HasMaterials: hasItems));
        }

        return new CraftBookSnapshot(cards, CraftExecutionEnabled: true, IsAdminView: isAdmin);
    }

    private float ResolveCraftCastSecondsLocked(
        PlayerCharacter character,
        CraftRecipeDefinition recipe,
        bool stationInReach)
    {
        var baseSeconds = recipe.DefaultCastSeconds > 0.05f
            ? recipe.DefaultCastSeconds
            : SkillCatalog.GetDefaultCastSeconds(recipe.SkillActionKind) ?? 2f;
        var duration = SkillRules.ResolveActionCastSeconds(
            character,
            recipe.SkillActionKind,
            _tuning,
            _skillTuning,
            baseSeconds);
        if (stationInReach && CraftStationKinds.IsStation(recipe.RequiredStationKind))
        {
            var speed = Math.Clamp(recipe.StationSpeedBonus, 0f, 0.75f);
            duration *= 1f - speed;
        }

        // Mundane crafts always use the labor cast bar — never complete on the same tick as start.
        return MathF.Max(0.75f, duration);
    }

    private InventoryContainer? FindCraftStationInReachLocked(PlayerCharacter ch, string? stationKind)
    {
        var containerType = CraftStationKinds.ToContainerType(stationKind);
        if (containerType is null)
        {
            return null;
        }

        InventoryContainer? best = null;
        var bestDistSq = float.MaxValue;
        foreach (var container in _worldContainers.Values)
        {
            if (!string.Equals(container.ContainerType, containerType, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!string.Equals(container.ZoneId, ch.ZoneId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var (available, _, dist) = InventoryRules.EvaluateAvailability(
                container,
                ch,
                isBurned: false,
                isKnockedOut: false);
            if (!available)
            {
                continue;
            }

            var d = dist ?? 0f;
            var distSq = d * d;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = container;
            }
        }

        return best;
    }

    private bool CompleteCraftSpendDepositLocked(
        SimulatedPlayer player,
        CraftRecipeDefinition recipe,
        bool usedStation,
        out string message)
    {
        var ch = player.Character;
        var inv = InventoryForLocked(player);
        foreach (var input in recipe.Inputs)
        {
            if (!inv.Has(input.ItemDefinitionId, input.Quantity))
            {
                var label = ResolveItemDisplayNameLocked(input.ItemDefinitionId);
                message = $"Need {input.Quantity}× {label}.";
                return false;
            }
        }

        foreach (var input in recipe.Inputs)
        {
            var spend = inv.TrySpend(input.ItemDefinitionId, input.Quantity);
            if (!spend.Success)
            {
                message = string.IsNullOrWhiteSpace(spend.Message) ? "Could not spend materials." : spend.Message;
                return false;
            }
        }

        foreach (var output in recipe.Outputs)
        {
            inv.TryDeposit(output.ItemDefinitionId, output.Quantity, ch.X, ch.Y, ch.Z);
        }

        var qualityScale = 1f + (usedStation ? MathF.Max(0f, recipe.StationQualityBonus) : 0f);
        GrantSkillXpLocked(player, recipe.SkillActionKind, difficultyScale: qualityScale);
        player.IsDirtyForPersistence = true;
        ch.LastSeenAt = DateTime.UtcNow;

        var outSummary = string.Join(
            ", ",
            recipe.Outputs.Select(o => $"{o.Quantity}× {ResolveItemDisplayNameLocked(o.ItemDefinitionId)}"));
        var stationNote = usedStation ? " (station bonus)" : recipe.AllowsHandCraft ? " (hand craft)" : "";
        message = $"Crafted {outSummary}.{stationNote}";
        return true;
    }

    private void CompletePendingCraftLocked(SimulatedPlayer player, PendingWorldAction pending)
    {
        if (string.IsNullOrWhiteSpace(pending.CraftRecipeId))
        {
            return;
        }

        var recipe = CraftRecipeCatalog.GetRecipe(pending.CraftRecipeId);
        if (recipe is null)
        {
            return;
        }

        if (CraftStationKinds.HardRequiresStation(recipe.RequiredStationKind, recipe.AllowsHandCraft))
        {
            var station = FindCraftStationInReachLocked(player.Character, recipe.RequiredStationKind);
            if (station is null)
            {
                return;
            }
        }

        _ = CompleteCraftSpendDepositLocked(player, recipe, pending.CraftUsedStation, out _);
    }

    private string ResolveItemDisplayNameLocked(string itemDefinitionId) =>
        _itemCatalog.TryGetValue(itemDefinitionId, out var def) && !string.IsNullOrWhiteSpace(def.Name)
            ? def.Name
            : itemDefinitionId;

    private SkillTreeSnapshot BuildSkillTreeSnapshotLocked(PlayerCharacter character)
    {
        SkillCatalog.EnsurePlayerSkills(character);
        var maxLevel = _tuning.SkillMaxLevel;
        var nodes = new List<SkillNodeSnapshot>();

        foreach (var def in SkillCatalog.AllDefinitions.OrderBy(d => d.SortOrder).ThenBy(d => d.Name))
        {
            if (!SkillRules.IsSkillVisible(character, def))
            {
                continue;
            }

            var level = SkillRules.GetSkillValue(character, def.Id);
            var progress = SkillRules.ProgressToNext(character, def.Id, _tuning);
            // Synthetic action kind on the skill itself for display multipliers.
            var displayKind = SkillCatalog.AllActionBindings
                .FirstOrDefault(b => string.Equals(b.PrimarySkillId, def.Id, StringComparison.OrdinalIgnoreCase))
                ?.ActionKind;
            var mods = displayKind is not null
                ? SkillRules.ResolveActionModifiers(character, displayKind, _tuning, _skillTuning)
                : new SkillRules.ActionModifiers(1f, 1f, 1f, false);

            // If no binding, still show Speed/Yield/Quality progress from level for skills with those flags.
            if (displayKind is null)
            {
                var progress01 = Math.Clamp((level - 1f) / Math.Max(1f, maxLevel - 1f), 0f, 1f);
                var skillTune = SkillTuningStore.Get(_skillTuning, def.Id);
                var speedBonus = SkillTuningStore.ResolveSpeedBonus(_tuning, skillTune);
                var yieldBonus = SkillTuningStore.ResolveYieldBonus(_tuning, skillTune);
                var qualityBonus = SkillTuningStore.ResolveQualityBonus(_tuning, skillTune);
                var speed = def.Effects.HasFlag(SkillEffectFlags.Speed)
                    ? 1f / (1f + progress01 * speedBonus)
                    : 1f;
                var yield = def.Effects.HasFlag(SkillEffectFlags.Yield)
                    ? 1f + progress01 * yieldBonus
                    : 1f;
                var quality = def.Effects.HasFlag(SkillEffectFlags.Quality)
                    ? 1f + progress01 * qualityBonus
                    : 1f;
                mods = new SkillRules.ActionModifiers(speed, yield, quality, false);
            }

            nodes.Add(new SkillNodeSnapshot(
                SkillId: def.Id,
                Name: def.Name,
                ParentId: def.ParentId,
                Description: def.Description,
                Level: MathF.Round(level, 2),
                Progress01: MathF.Round(progress, 3),
                SpeedMult: MathF.Round(mods.DurationMultiplier, 3),
                YieldMult: MathF.Round(mods.YieldMultiplier, 3),
                QualityMult: MathF.Round(mods.QualityMultiplier, 3),
                IsSacredArtsMirror: def.IsSacredArtsMirror,
                EffectsMask: (int)def.Effects,
                SortOrder: def.SortOrder,
                Depth: ComputeSkillDepth(def.Id)));
        }

        return new SkillTreeSnapshot(nodes, maxLevel);
    }

    private static int ComputeSkillDepth(string skillId)
    {
        var depth = 0;
        var guard = 0;
        var current = skillId;
        while (guard++ < 16)
        {
            var parent = SkillCatalog.GetParentId(current);
            if (string.IsNullOrWhiteSpace(parent))
            {
                break;
            }

            depth++;
            current = parent;
        }

        return depth;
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

            if (ContainerTypes.IsEquipment(dest.ContainerType))
            {
                result = new InventoryActionResult(false, "Use Equip to put gear into a Paper Doll slot.", BuildInventorySnapshotLocked(player));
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

            var message = $"Moved {moveQty}× {def.Name} from {source.Name} to {dest.Name}.";
            if (ContainerTypes.IsCraftStation(dest.ContainerType))
            {
                var discoveredNames = TryDiscoverRecipesFromStationStorageLocked(player, dest);
                if (discoveredNames.Count > 0)
                {
                    message += $" Discovered: {string.Join(", ", discoveredNames)}.";
                    player.IsDirtyForPersistence = true;
                }
            }

            modifiedContainers = [source.Clone(), dest.Clone()];
            result = new InventoryActionResult(
                true,
                message,
                BuildInventorySnapshotLocked(player));
            return true;
        }
    }

    /// <summary>
    /// When a craft station's storage holds a full input set for a skill-visible recipe,
    /// mark that recipe discovered (persisted on the character).
    /// </summary>
    private IReadOnlyList<string> TryDiscoverRecipesFromStationStorageLocked(
        SimulatedPlayer player,
        InventoryContainer station)
    {
        var stationKind = CraftStationKinds.FromContainerType(station.ContainerType);
        if (stationKind is null)
        {
            return Array.Empty<string>();
        }

        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var stack in station.Items)
        {
            if (string.IsNullOrWhiteSpace(stack.ItemDefinitionId) || stack.Quantity <= 0)
            {
                continue;
            }

            counts.TryGetValue(stack.ItemDefinitionId, out var existing);
            counts[stack.ItemDefinitionId] = existing + stack.Quantity;
        }

        var matches = CraftRecipeCatalog.MatchRecipesInStationStorage(
            player.Character,
            stationKind,
            counts);
        if (matches.Count == 0)
        {
            return Array.Empty<string>();
        }

        var newlyNamed = new List<string>();
        foreach (var recipe in matches)
        {
            if (!recipe.RequiresDiscovery)
            {
                continue;
            }

            if (!CraftRecipeCatalog.TryMarkDiscovered(player.Character, recipe.Id))
            {
                continue;
            }

            newlyNamed.Add(recipe.Name);
            EnqueueCelebrationLocked(
                player,
                "RecipeDiscovered",
                "Recipe discovered",
                $"{recipe.Name} — learned at {station.Name}.");
        }

        if (newlyNamed.Count > 0)
        {
            player.Character.LastSeenAt = DateTime.UtcNow;
        }

        return newlyNamed;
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

            if (string.Equals(def.Id, ResourceDropRules.WoodenBucketId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(def.Id, ResourceDropRules.WoodenBucketWaterId, StringComparison.OrdinalIgnoreCase))
            {
                return TryUseWoodenBucketLocked(player, container, item, def, out result, out modifiedContainer);
            }

            if (FloraCatalog.IsSeed(def.Id))
            {
                return TryBeginPlantSeedLocked(player, container, item, def, out result, out modifiedContainer);
            }

            if (SoulsmithCatalog.IsCompanionCoreItem(def.Id))
            {
                return TryAwakenCompanionCoreLocked(player, container, item, def, out result, out modifiedContainer);
            }

            var needRestore = SurvivalNeedsRules.RestoreForItem(def.Id);
            if (def.HealHealth <= 0f && def.RestoreMadra <= 0f && needRestore is null)
            {
                result = new InventoryActionResult(false, $"{def.Name} is not a consumable item.", BuildInventorySnapshotLocked(player));
                modifiedContainer = null;
                return false;
            }

            var effects = new List<string>(4);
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

            if (needRestore is { } restore)
            {
                var hBefore = ch.Hunger;
                var tBefore = ch.Thirst;
                SurvivalNeedsRules.ApplyRestore(ch, restore.Hunger, restore.Thirst);
                var hGain = MathF.Round(ch.Hunger - hBefore, 1);
                var tGain = MathF.Round(ch.Thirst - tBefore, 1);
                if (hGain > 0.05f)
                {
                    effects.Add($"+{hGain:0.#} Hunger");
                }

                if (tGain > 0.05f)
                {
                    effects.Add($"+{tGain:0.#} Thirst");
                }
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

    private bool TryUseWoodenBucketLocked(
        SimulatedPlayer player,
        InventoryContainer container,
        InventoryItem item,
        ItemDefinition def,
        out InventoryActionResult result,
        out InventoryContainer? modifiedContainer)
    {
        if (string.Equals(def.Id, ResourceDropRules.WoodenBucketId, StringComparison.OrdinalIgnoreCase))
        {
            return TryFillWoodenBucketItemLocked(player, container, item, out result, out modifiedContainer);
        }

        return TryDouseWithWoodenBucketItemLocked(player, container, item, out result, out modifiedContainer);
    }

    private bool TryFillWoodenBucketItemLocked(
        SimulatedPlayer player,
        InventoryContainer container,
        InventoryItem item,
        out InventoryActionResult result,
        out InventoryContainer? modifiedContainer)
    {
        var ch = player.Character;
        var now = DateTime.UtcNow;
        if (!TryConsumeNearbyWaterForBucketLocked(ch, out var sourceLabel))
        {
            result = new InventoryActionResult(
                false,
                "No Water puddle or Water spring in reach to fill the bucket.",
                BuildInventorySnapshotLocked(player));
            modifiedContainer = null;
            return false;
        }

        TransformBucketItemLocked(container, item, ResourceDropRules.WoodenBucketWaterId);
        container.UpdatedAt = now;
        ch.LastSeenAt = now;
        player.IsDirtyForPersistence = true;
        _dirtyContainerIds.Add(container.Id);
        modifiedContainer = container.Clone();
        result = new InventoryActionResult(
            true,
            $"Filled the wooden bucket from {sourceLabel}.",
            BuildInventorySnapshotLocked(player));
        return true;
    }

    private bool TryDouseWithWoodenBucketItemLocked(
        SimulatedPlayer player,
        InventoryContainer container,
        InventoryItem item,
        out InventoryActionResult result,
        out InventoryContainer? modifiedContainer)
    {
        var ch = player.Character;
        var now = DateTime.UtcNow;
        var doused = ExtinguishBurnsInRadiusLocked(
            ch.ZoneId,
            ch.X,
            ch.Y,
            ch.Z,
            WorldFieldEffectCatalog.BucketExtinguishRadius);
        if (doused <= 0)
        {
            result = new InventoryActionResult(
                false,
                "No burning ground in reach to douse.",
                BuildInventorySnapshotLocked(player));
            modifiedContainer = null;
            return false;
        }

        TransformBucketItemLocked(container, item, ResourceDropRules.WoodenBucketId);
        container.UpdatedAt = now;
        ch.LastSeenAt = now;
        player.IsDirtyForPersistence = true;
        _dirtyContainerIds.Add(container.Id);
        modifiedContainer = container.Clone();
        result = new InventoryActionResult(
            true,
            $"Doused {doused} burn{(doused == 1 ? "" : "s")} with the bucket.",
            BuildInventorySnapshotLocked(player));
        return true;
    }

    private static void TransformBucketItemLocked(InventoryContainer container, InventoryItem item, string newDefinitionId)
    {
        // Keep the same row/slot so equipped hotbar actions swap empty ↔ filled cleanly.
        _ = container;
        item.ItemDefinitionId = newDefinitionId;
        item.Quantity = 1;
        item.UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Positional dagger strike: requires a living target in a forward cone whose back faces the attacker.
    /// </summary>
    private bool TryApplyBackstabLocked(
        SimulatedPlayer attacker,
        PlayerCore attackerCore,
        string aspect,
        ItemActionSpec action,
        float dirX,
        float dirY,
        DateTime now,
        out string message)
    {
        var ch = attacker.Character;
        SimulatedPlayer? best = null;
        var bestScore = float.MaxValue;

        foreach (var target in _players.Values)
        {
            if (target.Character.Id == ch.Id ||
                target.RespawnSecondsRemaining > 0f ||
                !string.Equals(target.Character.ZoneId, ch.ZoneId, StringComparison.OrdinalIgnoreCase) ||
                MathF.Abs(target.Character.Z - ch.Z) > 0.85f)
            {
                continue;
            }

            var toX = target.Character.X - ch.X;
            var toY = target.Character.Y - ch.Y;
            var dist = MathF.Sqrt(toX * toX + toY * toY);
            if (dist < 0.15f || dist > action.Range + 0.35f)
            {
                continue;
            }

            var facing = (toX * dirX + toY * dirY) / dist;
            if (facing < 0.35f)
            {
                continue; // Must be roughly in front of the attacker.
            }

            if (!IsAttackerBehindTarget(attacker, target))
            {
                continue;
            }

            // Prefer closer + better aligned targets.
            var score = dist - facing * 0.8f;
            if (score < bestScore)
            {
                bestScore = score;
                best = target;
            }
        }

        if (best is null)
        {
            message = $"{action.Label} needs an exposed back in reach.";
            return false;
        }

        var physicalType = PhysicalDamageTypes.FromItemActionId(action.Id)
                           ?? PhysicalDamageTypes.Thrust;
        var meleePower = PlayerStatRules.ResolveMeleePowerMultiplier(ch, physicalType, _tuning);
        var backstabMult = action.BackstabMultiplier > 1.01f ? action.BackstabMultiplier : 1.75f;
        ApplyDamageToPlayerLocked(
            best,
            aspect,
            action.Power,
            attackerCore.CoreDensity,
            powerMultiplier: meleePower * backstabMult,
            aspectPotency: 1f,
            now,
            physicalDamageType: physicalType);
        message = $"{action.Label} catches {best.Character.Name} from behind!";
        return true;
    }

    private static bool IsAttackerBehindTarget(SimulatedPlayer attacker, SimulatedPlayer target)
    {
        var tFacingLen = MathF.Sqrt(target.FacingX * target.FacingX + target.FacingY * target.FacingY);
        var tfx = tFacingLen > 0.0001f ? target.FacingX / tFacingLen : 0f;
        var tfy = tFacingLen > 0.0001f ? target.FacingY / tFacingLen : 1f;

        var fromTargetX = attacker.Character.X - target.Character.X;
        var fromTargetY = attacker.Character.Y - target.Character.Y;
        var fromLen = MathF.Sqrt(fromTargetX * fromTargetX + fromTargetY * fromTargetY);
        if (fromLen < 0.05f)
        {
            return false;
        }

        // Behind = standing opposite the target's look direction.
        var alignment = (fromTargetX * tfx + fromTargetY * tfy) / fromLen;
        return alignment <= -0.35f;
    }

    /// <summary>
    /// Scoops from a nearby Water puddle (thins it) or a Water landmark aura source (Azure Spirit Spring).
    /// </summary>
    private bool TryConsumeNearbyWaterForBucketLocked(PlayerCharacter ch, out string sourceLabel)
    {
        ActiveWorldFieldEffect? puddle = null;
        var bestPuddle = float.MaxValue;
        foreach (var field in _worldFields)
        {
            if (!string.Equals(field.Kind, WorldFieldKinds.Puddle, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(field.ZoneId, ch.ZoneId, StringComparison.OrdinalIgnoreCase) ||
                MathF.Abs(field.Z - ch.Z) > 0.9f)
            {
                continue;
            }

            var dx = field.X - ch.X;
            var dy = field.Y - ch.Y;
            var d2 = dx * dx + dy * dy;
            var reach = field.Radius + ResourceDropRules.BucketWaterReach;
            if (d2 <= reach * reach && d2 < bestPuddle)
            {
                bestPuddle = d2;
                puddle = field;
            }
        }

        if (puddle is not null)
        {
            puddle.Intensity = MathF.Max(0f, puddle.Intensity - 0.35f);
            if (puddle.Intensity <= 0.08f)
            {
                _worldFields.Remove(puddle);
            }

            sourceLabel = "a nearby puddle";
            return true;
        }

        WorldAuraSource? spring = null;
        var bestSpring = float.MaxValue;
        foreach (var source in _auraField.GetSources(ch.ZoneId))
        {
            if (!source.IsActive ||
                !string.Equals(source.Aspect, AuraAspects.Water, StringComparison.OrdinalIgnoreCase) ||
                MathF.Abs(source.Z - ch.Z) > 0.9f)
            {
                continue;
            }

            var dx = source.X - ch.X;
            var dy = source.Y - ch.Y;
            var d2 = dx * dx + dy * dy;
            var reach = MathF.Max(source.Radius * 0.45f, ResourceDropRules.BucketWaterReach);
            if (d2 <= reach * reach && d2 < bestSpring)
            {
                bestSpring = d2;
                spring = source;
            }
        }

        if (spring is not null)
        {
            sourceLabel = string.IsNullOrWhiteSpace(spring.Name) ? "a Water spring" : spring.Name;
            return true;
        }

        sourceLabel = string.Empty;
        return false;
    }

    /// <summary>
    /// Performs a weapon/tool action defined on an <see cref="ItemDefinition"/> (Attack, Dig, Flatten, Raise, Mine).
    /// Terrain-sculpting actions return upserted/removed vertices for SQL write-behind by the hub.
    /// </summary>
    public bool TryUseItemAction(
        string connectionId,
        Guid containerId,
        Guid itemId,
        string actionId,
        out InventoryActionResult result,
        out IReadOnlyList<TerrainVertex> terrainUpserted,
        out IReadOnlyList<(int X, int Y)> terrainRemoved)
    {
        lock (_simLock)
        {
            terrainUpserted = Array.Empty<TerrainVertex>();
            terrainRemoved = Array.Empty<(int X, int Y)>();

            if (!_players.TryGetValue(connectionId, out var player))
            {
                result = new InventoryActionResult(false, "No active character session.", null);
                return false;
            }

            if (player.RespawnSecondsRemaining > 0f)
            {
                result = new InventoryActionResult(false, "Cannot use weapons or tools while knocked out.", BuildInventorySnapshotLocked(player));
                return false;
            }

            if (player.ItemActionCooldownRemaining > 0f)
            {
                result = new InventoryActionResult(
                    false,
                    $"Action recharging ({player.ItemActionCooldownRemaining:0.0}s).",
                    BuildInventorySnapshotLocked(player));
                return false;
            }

            if (player.PendingAction is { RemainingSeconds: > 0f })
            {
                result = new InventoryActionResult(
                    false,
                    $"Busy: {player.PendingAction.Label} ({player.PendingAction.RemainingSeconds:0.0}s left).",
                    BuildInventorySnapshotLocked(player));
                return false;
            }

            var ch = player.Character;
            var container = FindAccessibleContainerRecordLocked(ch.Id, containerId);
            if (container is null)
            {
                result = new InventoryActionResult(false, "Container not found.", BuildInventorySnapshotLocked(player));
                return false;
            }

            if (!ContainerTypes.IsEquipment(container.ContainerType))
            {
                result = new InventoryActionResult(
                    false,
                    "Equip the item on your Paper Doll to use its abilities.",
                    BuildInventorySnapshotLocked(player));
                return false;
            }

            var (avail, reason, _) = InventoryRules.EvaluateAvailability(
                container, ch, player.BurnSecondsRemaining > 0f, player.RespawnSecondsRemaining > 0f);
            if (!avail)
            {
                result = new InventoryActionResult(false, $"{container.Name}: {reason}.", BuildInventorySnapshotLocked(player));
                return false;
            }

            var item = container.Items.FirstOrDefault(i => i.Id == itemId);
            if (item is null || !_itemCatalog.TryGetValue(item.ItemDefinitionId, out var def))
            {
                result = new InventoryActionResult(false, "Item not found.", BuildInventorySnapshotLocked(player));
                return false;
            }

            var action = ItemActionCatalog.Find(def.ActionsJson, actionId);
            if (action is null)
            {
                result = new InventoryActionResult(
                    false,
                    $"{def.Name} has no action '{actionId}'.",
                    BuildInventorySnapshotLocked(player));
                return false;
            }

            var dirLen = MathF.Sqrt(player.FacingX * player.FacingX + player.FacingY * player.FacingY);
            var dirX = dirLen > 0.0001f ? player.FacingX / dirLen : 0f;
            var dirY = dirLen > 0.0001f ? player.FacingY / dirLen : 1f;
            var now = DateTime.UtcNow;
            var core = ch.EnsureActiveCore();
            var aspect = string.IsNullOrWhiteSpace(action.Aspect)
                ? core.GetDominantAspect()
                : AuraAspects.Normalize(action.Aspect);

            string message;
            switch (action.Kind)
            {
                case ItemActionKinds.Attack:
                {
                    var physicalType = PhysicalDamageTypes.FromItemActionId(action.Id)
                                       ?? PhysicalDamageTypes.Slash;
                    var meleePower = PlayerStatRules.ResolveMeleePowerMultiplier(ch, physicalType, _tuning);
                    var (clippedRange, hitTile, hitTerrain, impactX, impactY) =
                        TraceRayImpactGlobalLocked(ch.ZoneId, ch.X, ch.Y, ch.Z, dirX, dirY, action.Range);
                    ApplyRaySkillDamageLocked(
                        player,
                        core,
                        aspect,
                        action.Power,
                        powerMultiplier: meleePower,
                        aspectPotency: 1f,
                        dirX,
                        dirY,
                        clippedRange,
                        hitTile,
                        hitTerrain,
                        impactX,
                        impactY,
                        now,
                        physicalType);
                    EmitMeleeSwingEffectLocked(
                        player,
                        aspect,
                        physicalType,
                        dirX,
                        dirY,
                        MathF.Max(0.85f, clippedRange));

                    // Weapon skill XP (+ parent Fighting via catalog parent share).
                    var weaponBinding = SkillStatCatalog.GetWeaponBinding(physicalType);
                    if (weaponBinding is not null)
                    {
                        GrantSkillXpLocked(player, weaponBinding.SkillActionKind);
                    }
                    else
                    {
                        GrantSkillXpLocked(player, SkillActionKinds.MeleeHit);
                    }

                    message = hitTile is not null
                        ? $"{def.Name}: {action.Label} struck {hitTile.TileType}."
                        : $"{def.Name}: {action.Label}!";
                    break;
                }
                case ItemActionKinds.Cleave:
                {
                    var physicalType = PhysicalDamageTypes.FromItemActionId(action.Id)
                                       ?? PhysicalDamageTypes.Slash;
                    var meleePower = PlayerStatRules.ResolveMeleePowerMultiplier(ch, physicalType, _tuning);
                    var radius = action.AreaRadius > 0.05f ? action.AreaRadius : MathF.Max(1.1f, action.Range * 0.75f);
                    var centerX = ch.X + dirX * MathF.Max(0.6f, action.Range * 0.55f);
                    var centerY = ch.Y + dirY * MathF.Max(0.6f, action.Range * 0.55f);
                    ApplyAreaSkillDamageLocked(
                        ch.Id,
                        ch.ZoneId,
                        centerX,
                        centerY,
                        ch.Z,
                        radius,
                        aspect,
                        action.Power,
                        core.CoreDensity,
                        powerMultiplier: meleePower,
                        aspectPotency: 1f,
                        damageTerrain: true,
                        now,
                        damageCaster: false,
                        physicalDamageType: physicalType);
                    EmitMeleeSwingEffectLocked(
                        player,
                        aspect,
                        physicalType,
                        dirX,
                        dirY,
                        MathF.Max(1.1f, radius));
                    var cleaveBinding = SkillStatCatalog.GetWeaponBinding(physicalType);
                    GrantSkillXpLocked(player, cleaveBinding?.SkillActionKind ?? SkillActionKinds.MeleeHit);
                    message = $"{def.Name}: {action.Label} sweeps the area!";
                    break;
                }
                case ItemActionKinds.Backstab:
                {
                    if (!TryApplyBackstabLocked(
                            player,
                            core,
                            aspect,
                            action,
                            dirX,
                            dirY,
                            now,
                            out var backstabMsg))
                    {
                        result = new InventoryActionResult(false, backstabMsg, BuildInventorySnapshotLocked(player));
                        return false;
                    }

                    var backstabType = PhysicalDamageTypes.FromItemActionId(action.Id)
                                       ?? PhysicalDamageTypes.Thrust;
                    EmitMeleeSwingEffectLocked(
                        player,
                        aspect,
                        backstabType,
                        dirX,
                        dirY,
                        MathF.Max(0.9f, action.Range));
                    var backstabBinding = SkillStatCatalog.GetWeaponBinding(backstabType);
                    GrantSkillXpLocked(player, backstabBinding?.SkillActionKind ?? SkillActionKinds.MeleeHit);
                    message = backstabMsg;
                    break;
                }
                case ItemActionKinds.GatherWater:
                {
                    if (!string.Equals(def.Id, ResourceDropRules.WoodenBucketId, StringComparison.OrdinalIgnoreCase))
                    {
                        result = new InventoryActionResult(
                            false,
                            "Only an empty wooden bucket can gather water.",
                            BuildInventorySnapshotLocked(player));
                        return false;
                    }

                    if (!TryFillWoodenBucketItemLocked(player, container, item, out result, out _))
                    {
                        return false;
                    }

                    // Cooldown still applies below; inventory snapshot already built.
                    message = result.Message;
                    break;
                }
                case ItemActionKinds.Douse:
                {
                    if (!string.Equals(def.Id, ResourceDropRules.WoodenBucketWaterId, StringComparison.OrdinalIgnoreCase))
                    {
                        result = new InventoryActionResult(
                            false,
                            "Only a water-filled bucket can douse fires.",
                            BuildInventorySnapshotLocked(player));
                        return false;
                    }

                    if (!TryDouseWithWoodenBucketItemLocked(player, container, item, out result, out _))
                    {
                        return false;
                    }

                    message = result.Message;
                    break;
                }
                case ItemActionKinds.Mine:
                {
                    var (clippedRange, hitTile, hitTerrain, impactX, impactY) =
                        TraceRayImpactGlobalLocked(ch.ZoneId, ch.X, ch.Y, ch.Z, dirX, dirY, action.Range);
                    ApplyRaySkillDamageLocked(
                        player,
                        core,
                        aspect,
                        action.Power,
                        powerMultiplier: 1.15f,
                        aspectPotency: 1f,
                        dirX,
                        dirY,
                        clippedRange,
                        hitTile,
                        hitTerrain || true,
                        impactX,
                        impactY,
                        now);
                    message = hitTile is not null
                        ? $"{def.Name}: {action.Label} chips {hitTile.TileType}."
                        : $"{def.Name}: {action.Label} bites into the earth.";
                    break;
                }
                case ItemActionKinds.Chop:
                {
                    var (clippedRange, hitTile, hitTerrain, impactX, impactY) =
                        TraceRayImpactGlobalLocked(ch.ZoneId, ch.X, ch.Y, ch.Z, dirX, dirY, action.Range);
                    var woodTarget = hitTile is not null &&
                                     CombatRules.GetTileMaterial(hitTile.TileType) == DamageTargetMaterial.Wood;
                    ApplyRaySkillDamageLocked(
                        player,
                        core,
                        aspect,
                        action.Power,
                        powerMultiplier: woodTarget ? 1.35f : 0.85f,
                        aspectPotency: 1f,
                        dirX,
                        dirY,
                        clippedRange,
                        hitTile,
                        hitTerrain: false,
                        impactX,
                        impactY,
                        now);
                    message = hitTile is not null
                        ? $"{def.Name}: {action.Label} bites into {hitTile.TileType}."
                        : $"{def.Name}: {action.Label} swings wide.";
                    break;
                }
                case ItemActionKinds.Till:
                {
                    if (!TryBeginTillCastLocked(
                            player,
                            action.Label,
                            action.Range,
                            action.CastSeconds > 0f ? action.CastSeconds : null,
                            dirX,
                            dirY,
                            def.Id,
                            out result))
                    {
                        return false;
                    }

                    return true;
                }
                case ItemActionKinds.Harvest:
                {
                    if (!TryBeginHarvestCastLocked(
                            player,
                            action.Label,
                            action.Range,
                            action.CastSeconds > 0f ? action.CastSeconds : null,
                            dirX,
                            dirY,
                            def.Id,
                            out result))
                    {
                        return false;
                    }

                    return true;
                }
                case ItemActionKinds.Butcher:
                {
                    if (!TryBeginButcherCastLocked(
                            player,
                            action.Label,
                            action.Range,
                            action.CastSeconds > 0f ? action.CastSeconds : null,
                            def.Id,
                            out result))
                    {
                        return false;
                    }

                    return true;
                }
                case ItemActionKinds.Lead:
                {
                    if (!TryLeadLivestockLocked(player, action.Range, out message))
                    {
                        result = new InventoryActionResult(false, message, BuildInventorySnapshotLocked(player));
                        return false;
                    }

                    break;
                }
                case ItemActionKinds.Hitch:
                {
                    if (!TryHitchLivestockToPostLocked(player, action.Range, out message))
                    {
                        result = new InventoryActionResult(false, message, BuildInventorySnapshotLocked(player));
                        return false;
                    }

                    break;
                }
                case ItemActionKinds.Trap:
                {
                    if (!TrySetSnareLocked(player, action.Range, def.Id, out message))
                    {
                        result = new InventoryActionResult(false, message, BuildInventorySnapshotLocked(player));
                        return false;
                    }

                    GrantSkillXpLocked(player, SkillActionKinds.SetTrap);
                    break;
                }
                case ItemActionKinds.Ride:
                {
                    if (!TryBridleLivestockLocked(player, action.Range, out message))
                    {
                        result = new InventoryActionResult(false, message, BuildInventorySnapshotLocked(player));
                        return false;
                    }

                    GrantSkillXpLocked(player, SkillActionKinds.RideMount);
                    break;
                }
                case ItemActionKinds.Dig:
                case ItemActionKinds.Flatten:
                case ItemActionKinds.Raise:
                {
                    if (!TryBeginSculptCastLocked(
                            player,
                            action.Kind,
                            action.Label,
                            action.Range,
                            action.CastSeconds > 0f ? action.CastSeconds : null,
                            dirX,
                            dirY,
                            out result))
                    {
                        return false;
                    }

                    return true;
                }
                case ItemActionKinds.Build:
                {
                    // Client toggles player build mode from the hotbar; server placement is BuildWorldTile.
                    result = new InventoryActionResult(
                        true,
                        "Build mode: place Stone/Wood walls & floors. Spends Rough Stone or Cut Wood in reach.",
                        BuildInventorySnapshotLocked(player));
                    return true;
                }
                case ItemActionKinds.Repair:
                {
                    var repairRange = MathF.Max(action.Range, InventoryRules.WorldContainerReachDistance);
                    WorldTile? best = null;
                    var bestScore = float.MaxValue;
                    foreach (var candidate in _worldMap.GetTilesInRadius(
                        ch.ZoneId,
                        ch.X,
                        ch.Y,
                        ch.Z,
                        repairRange,
                        InventoryRules.WorldContainerMaxVerticalDelta))
                    {
                        var needed = ResourceDropRules.MaterialForStructure(candidate.TileType);
                        if (needed is null || candidate.Health >= candidate.MaxHealth - 0.05f)
                        {
                            continue;
                        }

                        var dx = (candidate.TileX + 0.5f) - ch.X;
                        var dy = (candidate.TileY + 0.5f) - ch.Y;
                        var dist = dx * dx + dy * dy;
                        // Prefer the structure you're facing.
                        var facing = dist > 0.0001f
                            ? (dx * dirX + dy * dirY) / MathF.Sqrt(dist)
                            : 1f;
                        var score = dist - facing * 2.5f;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            best = candidate;
                        }
                    }

                    if (best is null)
                    {
                        result = new InventoryActionResult(
                            false,
                            "No damaged structure within reach to repair.",
                            BuildInventorySnapshotLocked(player));
                        return false;
                    }

                    var materialId = ResourceDropRules.MaterialForStructure(best.TileType)!;
                    if (!TryBeginRepairCastLocked(
                        player,
                        best,
                        materialId,
                        preferredContainer: null,
                        preferredItem: null,
                        castSeconds: action.CastSeconds > 0f ? action.CastSeconds : null,
                        out result))
                    {
                        return false;
                    }

                    // Cast started — cooldown applies when the repair finishes.
                    return true;
                }
                default:
                    result = new InventoryActionResult(false, $"Unsupported action kind '{action.Kind}'.", BuildInventorySnapshotLocked(player));
                    return false;
            }

            var cooldownKind = SkillCatalog.SkillActionForItemAction(action.Kind);
            var cooldown = action.CooldownSeconds;
            if (cooldownKind is not null)
            {
                cooldown = SkillRules.ScaleDuration(ch, cooldownKind, cooldown, _tuning, _skillTuning);
            }

            if (string.Equals(cooldownKind, SkillActionKinds.Mine, StringComparison.OrdinalIgnoreCase))
            {
                GrantSkillXpLocked(player, SkillActionKinds.Mine);
            }
            else if (string.Equals(cooldownKind, SkillActionKinds.ChopTree, StringComparison.OrdinalIgnoreCase))
            {
                GrantSkillXpLocked(player, SkillActionKinds.ChopTree);
            }

            player.ItemActionCooldownRemaining = cooldown;
            ch.LastSeenAt = now;
            player.IsDirtyForPersistence = true;

            result = new InventoryActionResult(true, message, BuildInventorySnapshotLocked(player));
            return true;
        }
    }

    /// <summary>
    /// Equips one item into its Paper Doll slot. Whatever already occupied that slot is swapped back into
    /// the source container (or the first personal container that can hold it).
    /// </summary>
    public bool TryEquipItem(
        string connectionId,
        Guid sourceContainerId,
        Guid itemId,
        out InventoryActionResult result,
        out IReadOnlyList<InventoryContainer> modifiedContainers)
    {
        lock (_simLock)
        {
            modifiedContainers = Array.Empty<InventoryContainer>();
            if (!_players.TryGetValue(connectionId, out var player))
            {
                result = new InventoryActionResult(false, "No active character session.", null);
                return false;
            }

            var ch = player.Character;
            var isBurned = player.BurnSecondsRemaining > 0f;
            var isKo = player.RespawnSecondsRemaining > 0f;

            var source = FindAccessibleContainerRecordLocked(ch.Id, sourceContainerId);
            if (source is null || !InventoryRules.CanViewerInspectContainer(source, ch.Id))
            {
                result = new InventoryActionResult(false, "Container not found.", BuildInventorySnapshotLocked(player));
                return false;
            }

            if (ContainerTypes.IsEquipment(source.ContainerType))
            {
                result = new InventoryActionResult(false, "That item is already equipped.", BuildInventorySnapshotLocked(player));
                return false;
            }

            if (ContainerTypes.IsGroundItem(source.ContainerType))
            {
                result = new InventoryActionResult(false, "Pick the item up before equipping it.", BuildInventorySnapshotLocked(player));
                return false;
            }

            var (srcOk, srcReason, _) = InventoryRules.EvaluateAvailability(source, ch, isBurned, isKo);
            if (!srcOk)
            {
                result = new InventoryActionResult(false, $"{source.Name}: {srcReason}.", BuildInventorySnapshotLocked(player));
                return false;
            }

            var item = source.Items.FirstOrDefault(i => i.Id == itemId);
            if (item is null || !_itemCatalog.TryGetValue(item.ItemDefinitionId, out var def))
            {
                result = new InventoryActionResult(false, "Item not found.", BuildInventorySnapshotLocked(player));
                return false;
            }

            var slot = EquipSlots.Normalize(def.EquipSlot);
            if (slot is null)
            {
                result = new InventoryActionResult(false, $"{def.Name} cannot be equipped.", BuildInventorySnapshotLocked(player));
                return false;
            }

            if ((string.Equals(slot, EquipSlots.ProstheticArm, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(slot, EquipSlots.ProstheticEye, StringComparison.OrdinalIgnoreCase)) &&
                !SoulsmithCatalog.HasProstheticSlotUnlocked(ch, slot))
            {
                result = new InventoryActionResult(
                    false,
                    $"{def.Name} needs a quest-unlocked body slot before it can be worn.",
                    BuildInventorySnapshotLocked(player));
                return false;
            }

            var equipment = EnsureEquipmentContainerLocked(ch.Id);
            var (eqOk, eqReason, _) = InventoryRules.EvaluateAvailability(equipment, ch, isBurned, isKo);
            if (!eqOk)
            {
                result = new InventoryActionResult(false, $"Cannot change gear: {eqReason}.", BuildInventorySnapshotLocked(player));
                return false;
            }

            var occupant = FindEquippedInSlotLocked(equipment, slot);
            ItemDefinition? occupantDef = null;
            InventoryContainer? occupantDest = null;

            if (occupant is not null)
            {
                _itemCatalog.TryGetValue(occupant.ItemDefinitionId, out occupantDef);
                if (occupantDef is null)
                {
                    result = new InventoryActionResult(false, "The equipped item in that slot is unknown.", BuildInventorySnapshotLocked(player));
                    return false;
                }

                // Validate against the source as it will look once the new item leaves it.
                var sourceAfter = source.Clone();
                var simItem = sourceAfter.Items.First(i => i.Id == itemId);
                simItem.Quantity -= 1;
                if (simItem.Quantity <= 0)
                {
                    sourceAfter.Items.Remove(simItem);
                }

                if (InventoryRules.ValidateCanPlaceItem(sourceAfter, occupantDef, occupant.Quantity, _itemCatalog).CanPlace)
                {
                    occupantDest = source;
                }
                else
                {
                    occupantDest = FindUnequipDestinationLocked(player, occupantDef, occupant.Quantity, exclude: source.Id);
                }

                if (occupantDest is null)
                {
                    result = new InventoryActionResult(
                        false,
                        $"No room to stow {occupantDef.Name} — free space before swapping.",
                        BuildInventorySnapshotLocked(player));
                    return false;
                }
            }

            var equipmentAfter = equipment.Clone();
            if (occupant is not null)
            {
                equipmentAfter.Items.RemoveAll(i => i.Id == occupant.Id);
            }

            var (canEquip, equipErr) = InventoryRules.ValidateCanPlaceItem(equipmentAfter, def, 1, _itemCatalog);
            if (!canEquip)
            {
                result = new InventoryActionResult(false, equipErr ?? $"Cannot equip {def.Name}.", BuildInventorySnapshotLocked(player));
                return false;
            }

            item.Quantity -= 1;
            if (item.Quantity <= 0)
            {
                source.Items.Remove(item);
                ReindexSlots(source);
            }

            if (occupant is not null && occupantDef is not null && occupantDest is not null)
            {
                equipment.Items.Remove(occupant);
                ReindexSlots(equipment);
                AddItemToContainerLocked(occupantDest, occupantDef, occupant.Quantity);
            }

            AddItemToContainerLocked(equipment, def, 1);

            var now = DateTime.UtcNow;
            source.UpdatedAt = now;
            equipment.UpdatedAt = now;
            if (occupantDest is not null)
            {
                occupantDest.UpdatedAt = now;
            }

            var touched = new List<InventoryContainer> { source, equipment };
            if (occupantDest is not null && touched.All(c => c.Id != occupantDest.Id))
            {
                touched.Add(occupantDest);
            }

            modifiedContainers = touched.Select(c => c.Clone()).ToArray();
            var swapNote = occupantDef is not null && occupantDest is not null
                ? $" {occupantDef.Name} returned to {occupantDest.Name}."
                : string.Empty;
            result = new InventoryActionResult(
                true,
                $"Equipped {def.Name} ({slot}).{swapNote}",
                BuildInventorySnapshotLocked(player));
            return true;
        }
    }

    /// <summary>
    /// Removes an equipped item from its Paper Doll slot into <paramref name="preferredDestContainerId"/>
    /// (when it can hold it) or the first personal container with room.
    /// </summary>
    public bool TryUnequipItem(
        string connectionId,
        Guid itemId,
        Guid? preferredDestContainerId,
        out InventoryActionResult result,
        out IReadOnlyList<InventoryContainer> modifiedContainers)
    {
        lock (_simLock)
        {
            modifiedContainers = Array.Empty<InventoryContainer>();
            if (!_players.TryGetValue(connectionId, out var player))
            {
                result = new InventoryActionResult(false, "No active character session.", null);
                return false;
            }

            var ch = player.Character;
            var equipment = EnsureEquipmentContainerLocked(ch.Id);
            var (eqOk, eqReason, _) = InventoryRules.EvaluateAvailability(
                equipment, ch, player.BurnSecondsRemaining > 0f, player.RespawnSecondsRemaining > 0f);
            if (!eqOk)
            {
                result = new InventoryActionResult(false, $"Cannot change gear: {eqReason}.", BuildInventorySnapshotLocked(player));
                return false;
            }

            var item = equipment.Items.FirstOrDefault(i => i.Id == itemId);
            if (item is null || !_itemCatalog.TryGetValue(item.ItemDefinitionId, out var def))
            {
                result = new InventoryActionResult(false, "That item is not equipped.", BuildInventorySnapshotLocked(player));
                return false;
            }

            InventoryContainer? dest = null;
            if (preferredDestContainerId is { } preferredId && preferredId != equipment.Id)
            {
                var preferred = FindAccessibleContainerRecordLocked(ch.Id, preferredId);
                if (preferred is not null &&
                    !ContainerTypes.IsGroundItem(preferred.ContainerType) &&
                    InventoryRules.CanViewerInspectContainer(preferred, ch.Id) &&
                    InventoryRules.EvaluateAvailability(preferred, ch, player.BurnSecondsRemaining > 0f, player.RespawnSecondsRemaining > 0f).IsAvailable &&
                    InventoryRules.ValidateCanPlaceItem(preferred, def, item.Quantity, _itemCatalog).CanPlace)
                {
                    dest = preferred;
                }
            }

            dest ??= FindUnequipDestinationLocked(player, def, item.Quantity, exclude: null);
            if (dest is null)
            {
                result = new InventoryActionResult(
                    false,
                    $"No room to stow {def.Name} — free space in Backpack, Hands, or Pockets.",
                    BuildInventorySnapshotLocked(player));
                return false;
            }

            equipment.Items.Remove(item);
            ReindexSlots(equipment);
            AddItemToContainerLocked(dest, def, item.Quantity);

            var now = DateTime.UtcNow;
            equipment.UpdatedAt = now;
            dest.UpdatedAt = now;

            modifiedContainers = [equipment.Clone(), dest.Clone()];
            result = new InventoryActionResult(
                true,
                $"Unequipped {def.Name} into {dest.Name}.",
                BuildInventorySnapshotLocked(player));
            return true;
        }
    }

    private InventoryContainer EnsureEquipmentContainerLocked(Guid characterId)
    {
        var personal = EnsurePersonalContainersLocked(characterId);
        var equipment = personal.FirstOrDefault(c => ContainerTypes.IsEquipment(c.ContainerType));
        if (equipment is not null)
        {
            return equipment;
        }

        var (name, maxSlots, maxWeight, maxBulk, stealable, isPrivate) = ContainerTypes.GetDefaults(ContainerTypes.Equipment);
        equipment = new InventoryContainer
        {
            Id = Guid.NewGuid(),
            OwnerCharacterId = characterId,
            ContainerType = ContainerTypes.Equipment,
            Name = name,
            MaxSlots = maxSlots,
            MaxWeight = maxWeight,
            MaxItemBulk = maxBulk,
            IsStealable = stealable,
            IsPrivate = isPrivate,
            IsEquipped = true,
            UpdatedAt = DateTime.UtcNow
        };
        personal.Add(equipment);
        return equipment;
    }

    private InventoryItem? FindEquippedInSlotLocked(InventoryContainer equipment, string slot) =>
        equipment.Items.FirstOrDefault(i =>
            _itemCatalog.TryGetValue(i.ItemDefinitionId, out var d) &&
            string.Equals(EquipSlots.Normalize(d.EquipSlot), slot, StringComparison.Ordinal));

    private InventoryContainer? FindUnequipDestinationLocked(
        SimulatedPlayer player,
        ItemDefinition def,
        int quantity,
        Guid? exclude)
    {
        var ch = player.Character;
        var isBurned = player.BurnSecondsRemaining > 0f;
        var isKo = player.RespawnSecondsRemaining > 0f;
        var personal = EnsurePersonalContainersLocked(ch.Id);

        foreach (var type in ContainerTypes.UnequipDestinationOrder)
        {
            var candidate = personal.FirstOrDefault(c => string.Equals(c.ContainerType, type, StringComparison.OrdinalIgnoreCase));
            if (candidate is null || candidate.Id == exclude)
            {
                continue;
            }

            if (!InventoryRules.EvaluateAvailability(candidate, ch, isBurned, isKo).IsAvailable)
            {
                continue;
            }

            if (InventoryRules.ValidateCanPlaceItem(candidate, def, quantity, _itemCatalog).CanPlace)
            {
                return candidate;
            }
        }

        return null;
    }

    private IReadOnlyList<EquippedItemActionSnapshot> BuildEquippedActionSnapshotsLocked(Guid characterId)
    {
        if (!_personalContainers.TryGetValue(characterId, out var personal))
        {
            return Array.Empty<EquippedItemActionSnapshot>();
        }

        var equipment = personal.FirstOrDefault(c => ContainerTypes.IsEquipment(c.ContainerType));
        if (equipment is null || equipment.Items.Count == 0)
        {
            return Array.Empty<EquippedItemActionSnapshot>();
        }

        static int SlotOrder(string? slot) => slot == EquipSlots.Weapon
            ? -1
            : EquipSlots.All.ToList().IndexOf(slot ?? string.Empty);

        var results = new List<EquippedItemActionSnapshot>();
        var equipped = equipment.Items
            .Select(i => (Item: i, Def: _itemCatalog.GetValueOrDefault(i.ItemDefinitionId)))
            .Where(x => x.Def is not null)
            .OrderBy(x => SlotOrder(EquipSlots.Normalize(x.Def!.EquipSlot)));

        foreach (var (item, def) in equipped)
        {
            var slot = EquipSlots.Normalize(def!.EquipSlot) ?? string.Empty;
            foreach (var action in ItemActionCatalog.Parse(def.ActionsJson))
            {
                results.Add(new EquippedItemActionSnapshot(
                    ContainerId: equipment.Id,
                    ItemId: item.Id,
                    ItemName: def.Name,
                    IconGlyph: def.IconGlyph,
                    EquipSlot: slot,
                    ActionId: action.Id,
                    Label: action.Label,
                    Kind: action.Kind,
                    Aspect: action.Aspect,
                    Range: action.Range,
                    CooldownSeconds: action.CooldownSeconds));
            }
        }

        return results;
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

            // Domestic livestock use the shared follow stepper, but Lead Rope is required to take the lead.
            if (DomesticAnimalCatalog.IsLivestock(container) && !container.IsFollowing)
            {
                result = new InventoryActionResult(
                    false,
                    $"Equip a Lead Rope and use Lead to take {container.Name}. Hitch parks them at a Hitch Post.",
                    BuildInventorySnapshotLocked(player));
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

            var dirLen = MathF.Sqrt(player.FacingX * player.FacingX + player.FacingY * player.FacingY);
            var fx = dirLen > 0.001f ? player.FacingX / dirLen : 0f;
            var fy = dirLen > 0.001f ? player.FacingY / dirLen : 1f;
            var targetX = ch.X + fx * 0.95f;
            var targetY = ch.Y + fy * 0.95f;
            var (placeX, placeY, placeZ) = _worldMap.ResolveMovementGlobal(ch.X, ch.Y, ch.Z, targetX, targetY);

            var now = DateTime.UtcNow;
            source.UpdatedAt = now;

            // Craft-station kits deploy a real Workbench/Sawmill/Forge world container (one kit → one station).
            if (CraftStationKitCatalog.ContainerTypeForKit(def.Id) is string stationType)
            {
                if (dropQty < 1)
                {
                    result = new InventoryActionResult(false, "Nothing to place.", BuildInventorySnapshotLocked(player));
                    modifiedSource = null;
                    createdGroundItem = null;
                    return false;
                }

                item.Quantity -= 1;
                if (item.Quantity <= 0)
                {
                    source.Items.Remove(item);
                    ReindexSlots(source);
                }

                var stationDefaults = ContainerTypes.GetDefaults(stationType);
                var stationId = Guid.NewGuid();
                var station = new InventoryContainer
                {
                    Id = stationId,
                    OwnerCharacterId = null,
                    ContainerType = stationType,
                    Name = CraftStationKitCatalog.DisplayNameForContainer(stationType),
                    MaxSlots = stationDefaults.MaxSlots,
                    MaxWeight = stationDefaults.MaxWeight,
                    MaxItemBulk = stationDefaults.MaxItemBulk,
                    IsStealable = stationDefaults.IsStealable,
                    IsPrivate = stationDefaults.IsPrivate,
                    IsEquipped = false,
                    IsFollowing = false,
                    ZoneId = ch.ZoneId,
                    X = MathF.Round(placeX, 2),
                    Y = MathF.Round(placeY, 2),
                    Z = MathF.Round(placeZ, 2),
                    UpdatedAt = now
                };
                _worldContainers[station.Id] = station;
                _dirtyContainerIds.Add(station.Id);
                _dirtyContainerIds.Add(source.Id);

                modifiedSource = source.Clone();
                createdGroundItem = station.Clone();
                result = new InventoryActionResult(
                    true,
                    $"Placed {station.Name} at ({placeX:F1}, {placeY:F1}, Z:{placeZ:F1}). Open Craft while in reach to use it.",
                    BuildInventorySnapshotLocked(player));
                return true;
            }

            item.Quantity -= dropQty;
            if (item.Quantity <= 0)
            {
                source.Items.Remove(item);
                ReindexSlots(source);
            }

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

            var verb = def.Bulk >= 11
                || string.Equals(def.Category, "Relic", StringComparison.OrdinalIgnoreCase)
                || string.Equals(def.Category, "Station", StringComparison.OrdinalIgnoreCase)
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
                if (candidate is null ||
                    ContainerTypes.IsGroundItem(candidate.ContainerType) ||
                    ContainerTypes.IsEquipment(candidate.ContainerType))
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
        var relativeZ = container.Z - _worldMap.GetTerrainHeightGlobal(container.X, container.Y);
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

            var mobility = HaulerMobility.Resolve(container);

            // Default Cart/Mule wait outside elevated floors; ClimbingRam / Phantom Hands may follow upstairs.
            var ownerGroundZ = _worldMap.GetTerrainHeightGlobal(ch.X, ch.Y);
            if (!mobility.CanFollowOntoElevatedSurfaces &&
                MathF.Abs(ch.Z - ownerGroundZ) > mobility.MaxOwnerElevationGap &&
                dist <= 4.5f)
            {
                continue;
            }

            var stepDist = MathF.Min(dist - 1.55f, mobility.FollowSpeed * _tuning.MoveSpeedMultiplier * dt);
            if (stepDist <= 0.001f)
            {
                continue;
            }

            var targetX = container.X + (dx / dist) * stepDist;
            var targetY = container.Y + (dy / dist) * stepDist;
            var (resolvedX, resolvedY, resolvedZ) = _worldMap.ResolveMovementGlobal(
                container.X,
                container.Y,
                container.Z,
                targetX,
                targetY);

            var resolvedGroundZ = _worldMap.GetTerrainHeightGlobal(resolvedX, resolvedY);
            var elevatedStep = MathF.Abs(resolvedZ - resolvedGroundZ) > 0.35f;
            // Today elevated == stairs/upper floors. Profiles with CanFollowOntoElevatedSurfaces
            // (Phantom Hands, future Climbing Ram) may follow; Cart/Mule wait outside.
            // CanUseStairs / CanUseRamps are reserved for finer surface filters later.
            if (elevatedStep && !mobility.CanFollowOntoElevatedSurfaces)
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
        var enc = InventoryRules.ComputeHandsEncumbranceMultiplier(weight);

        SimulatedPlayer? owner = null;
        foreach (var p in _players.Values)
        {
            if (p.Character.Id == characterId)
            {
                owner = p;
                break;
            }
        }

        if (owner?.ActiveEnforcer is { RemainingSeconds: > 0f, CarryEncumbranceRelief: > 0.01f } enf)
        {
            // Relief pulls encumbrance back toward 1.0 (full speed).
            enc = 1f - (1f - enc) * (1f - Math.Clamp(enf.CarryEncumbranceRelief, 0f, 0.95f));
        }

        return enc;
    }


    private void PromoteContainerToGlobalLocked(InventoryContainer container)
    {
        if (string.IsNullOrWhiteSpace(container.ZoneId) ||
            !_chunkWorld.TryGetPlacement(container.ZoneId, out var placement))
        {
            return;
        }

        if (placement.ContainsLocal(container.X, container.Y))
        {
            container.X = placement.ToGlobalX(container.X);
            container.Y = placement.ToGlobalY(container.Y);
        }
    }

    private IReadOnlyList<WorldContainerSnapshot> GetVisibleWorldContainersLocked(SimulatedPlayer viewer, int chunkRadius)
    {
        if (_worldContainers.Count == 0)
        {
            return Array.Empty<WorldContainerSnapshot>();
        }

        var results = new List<WorldContainerSnapshot>();

        foreach (var c in _worldContainers.Values)
        {
            if (c.IsPrivate)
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
                EmittedAuraAspect: groundDef?.EmittedAuraAspect
                    ?? ValleyCraftExpansionCatalog.AuraEmissionForHauler(c.HaulerProfile)?.Aspect,
                HaulerProfile: c.HaulerProfile));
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
                ColorHex: def.ColorHex,
                Actions: ItemActionCatalog.ToViews(def.ActionsJson),
                EquipSlot: EquipSlots.Normalize(def.EquipSlot)));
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
    /// Begins a timed repair on a specific damaged structure. Requires an equipped hammer and matching material;
    /// the material is spent when the cast finishes.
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
            modifiedContainer = null;
            repairedTile = null;
            if (!_players.TryGetValue(connectionId, out var player))
            {
                result = new InventoryActionResult(false, "No active character session.", null);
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
                return false;
            }

            var materialId = ResourceDropRules.MaterialForStructure(tile.TileType);
            if (materialId is null)
            {
                result = new InventoryActionResult(false, "Trees, rocks, and bushes are harvested, not repaired.", BuildInventorySnapshotLocked(player));
                return false;
            }

            return TryBeginRepairCastLocked(
                player,
                tile,
                materialId,
                preferredContainer: null,
                preferredItem: null,
                castSeconds: null,
                out result);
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
        modifiedContainer = null;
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
            return false;
        }

        return TryBeginRepairCastLocked(player, best, def.Id, container, item, castSeconds: null, out result);
    }

    private bool TryBeginRepairCastLocked(
        SimulatedPlayer player,
        WorldTile tile,
        string materialId,
        InventoryContainer? preferredContainer,
        InventoryItem? preferredItem,
        float? castSeconds,
        out InventoryActionResult result)
    {
        var ch = player.Character;
        if (player.RespawnSecondsRemaining > 0f)
        {
            result = new InventoryActionResult(false, "Cannot repair while knocked out.", BuildInventorySnapshotLocked(player));
            return false;
        }

        if (player.PendingAction is { RemainingSeconds: > 0f })
        {
            result = new InventoryActionResult(
                false,
                $"Busy: {player.PendingAction.Label} ({player.PendingAction.RemainingSeconds:0.0}s left).",
                BuildInventorySnapshotLocked(player));
            return false;
        }

        if (player.ItemActionCooldownRemaining > 0f)
        {
            result = new InventoryActionResult(
                false,
                $"Action recharging ({player.ItemActionCooldownRemaining:0.0}s).",
                BuildInventorySnapshotLocked(player));
            return false;
        }

        if (FindEquippedRepairToolLocked(ch.Id) is null)
        {
            result = new InventoryActionResult(
                false,
                "Equip an Iron Hammer to repair structures.",
                BuildInventorySnapshotLocked(player));
            return false;
        }

        if (tile.Health >= tile.MaxHealth - 0.05f)
        {
            result = new InventoryActionResult(false, "That structure is already in good repair.", BuildInventorySnapshotLocked(player));
            return false;
        }

        if (!IsWithinRepairReach(ch, tile))
        {
            result = new InventoryActionResult(false, "Move closer to repair that.", BuildInventorySnapshotLocked(player));
            return false;
        }

        var inv = InventoryForLocked(player);
        InventoryContainer? source = preferredContainer;
        InventoryItem? stack = preferredItem;
        if (source is null || stack is null ||
            !string.Equals(stack.ItemDefinitionId, materialId, StringComparison.OrdinalIgnoreCase) ||
            stack.Quantity <= 0 ||
            !source.Items.Contains(stack))
        {
            var handle = inv.FindStack(materialId);
            if (handle is null)
            {
                var name = _itemCatalog.TryGetValue(materialId, out var missing) ? missing.Name : materialId;
                result = new InventoryActionResult(
                    false,
                    $"You need {name} in your bags, hitching cart/pack, or nearby piles to repair that.",
                    BuildInventorySnapshotLocked(player));
                return false;
            }

            source = FindAccessibleContainerRecordLocked(ch.Id, handle.Value.ContainerId);
            stack = source?.Items.FirstOrDefault(i => i.Id == handle.Value.ItemId);
            if (source is null || stack is null)
            {
                var name = _itemCatalog.TryGetValue(materialId, out var missingDef) ? missingDef.Name : materialId;
                result = new InventoryActionResult(
                    false,
                    $"You need {name} to repair that.",
                    BuildInventorySnapshotLocked(player));
                return false;
            }
        }

        var hammer = FindEquippedRepairToolLocked(ch.Id);
        var repairKind = ResourceDropRules.RepairSkillActionForMaterial(materialId);
        var duration = SkillRules.ResolveActionCastSeconds(
            ch,
            repairKind,
            _tuning,
            _skillTuning,
            castSeconds ?? hammer?.Action.CastSeconds);

        var label = $"Repairing {tile.TileType}";
        var reach = MathF.Max(InventoryRules.WorldContainerReachDistance, 2.2f);
        player.PendingAction = new PendingWorldAction
        {
            Kind = PendingActionKind.Repair,
            Label = label,
            TotalSeconds = duration,
            RemainingSeconds = duration,
            ZoneId = tile.ZoneId,
            AnchorX = tile.TileX + 0.5f,
            AnchorY = tile.TileY + 0.5f,
            AnchorZ = tile.Z,
            MaxReach = reach,
            TargetX = tile.TileX,
            TargetY = tile.TileY,
            TargetZ = tile.Z,
            MaterialId = materialId,
            PreferredContainerId = source.Id,
            PreferredItemId = stack.Id
        };

        ch.LastSeenAt = DateTime.UtcNow;
        result = new InventoryActionResult(
            true,
            $"{label}… ({duration:0.0}s)",
            BuildInventorySnapshotLocked(player));
        return true;
    }

    private void StepPendingWorldActionLocked(SimulatedPlayer player, float dt)
    {
        var pending = player.PendingAction;
        if (pending is null)
        {
            return;
        }

        if (player.RespawnSecondsRemaining > 0f)
        {
            player.PendingAction = null;
            return;
        }

        var ch = player.Character;
        if (!IsWithinActionReach(ch, pending))
        {
            player.PendingAction = null;
            return;
        }

        if (pending.Kind == PendingActionKind.Repair &&
            FindEquippedRepairToolLocked(ch.Id) is null)
        {
            player.PendingAction = null;
            return;
        }

        if (pending.Kind == PendingActionKind.Build &&
            FindEquippedToolWithActionLocked(ch.Id, ItemActionKinds.Build) is null)
        {
            player.PendingAction = null;
            return;
        }

        if (pending.Kind == PendingActionKind.Craft &&
            !string.IsNullOrWhiteSpace(pending.CraftRecipeId))
        {
            var craftRecipe = CraftRecipeCatalog.GetRecipe(pending.CraftRecipeId);
            if (craftRecipe is not null &&
                CraftStationKinds.HardRequiresStation(craftRecipe.RequiredStationKind, craftRecipe.AllowsHandCraft) &&
                FindCraftStationInReachLocked(ch, craftRecipe.RequiredStationKind) is null)
            {
                player.PendingAction = null;
                return;
            }
        }

        pending.RemainingSeconds = MathF.Max(0f, pending.RemainingSeconds - dt);
        if (pending.RemainingSeconds > 0f)
        {
            return;
        }

        player.PendingAction = null;
        CompletePendingWorldActionLocked(player, pending);
    }

    private static bool IsWithinActionReach(PlayerCharacter ch, PendingWorldAction pending)
    {
        if (!string.Equals(ch.ZoneId, pending.ZoneId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var dx = ch.X - pending.AnchorX;
        var dy = ch.Y - pending.AnchorY;
        var reach = pending.MaxReach;
        return dx * dx + dy * dy <= reach * reach &&
               MathF.Abs(ch.Z - pending.AnchorZ) <= InventoryRules.WorldContainerMaxVerticalDelta + 0.6f;
    }

    private void CompletePendingWorldActionLocked(SimulatedPlayer player, PendingWorldAction pending)
    {
        switch (pending.Kind)
        {
            case PendingActionKind.Repair:
                CompletePendingRepairLocked(player, pending);
                break;
            case PendingActionKind.Dig:
            case PendingActionKind.Raise:
            case PendingActionKind.Flatten:
                CompletePendingSculptLocked(player, pending);
                break;
            case PendingActionKind.Till:
                CompletePendingTillLocked(player, pending);
                break;
            case PendingActionKind.Harvest:
                CompletePendingHarvestLocked(player, pending);
                break;
            case PendingActionKind.Butcher:
                CompletePendingButcherLocked(player, pending);
                break;
            case PendingActionKind.Build:
                CompletePendingBuildLocked(player, pending);
                break;
            case PendingActionKind.Craft:
                CompletePendingCraftLocked(player, pending);
                break;
            case PendingActionKind.Plant:
                CompletePendingPlantLocked(player, pending);
                break;
        }
    }

    private bool TryBeginPlantSeedLocked(
        SimulatedPlayer player,
        InventoryContainer container,
        InventoryItem item,
        ItemDefinition def,
        out InventoryActionResult result,
        out InventoryContainer? modifiedContainer)
    {
        modifiedContainer = null;
        var ch = player.Character;
        if (player.PendingAction is { RemainingSeconds: > 0f })
        {
            result = new InventoryActionResult(
                false,
                $"Busy: {player.PendingAction.Label} ({player.PendingAction.RemainingSeconds:0.0}s left).",
                BuildInventorySnapshotLocked(player));
            return false;
        }

        var plantedType = FloraCatalog.PlantedTileTypeForSeed(def.Id);
        if (plantedType is null)
        {
            result = new InventoryActionResult(false, $"{def.Name} cannot be planted.", BuildInventorySnapshotLocked(player));
            return false;
        }

        var dirLen = MathF.Sqrt(player.FacingX * player.FacingX + player.FacingY * player.FacingY);
        var fx = dirLen > 0.001f ? player.FacingX / dirLen : 0f;
        var fy = dirLen > 0.001f ? player.FacingY / dirLen : 1f;
        var aimX = ch.X + fx * 1.05f;
        var aimY = ch.Y + fy * 1.05f;
        var (placeX, placeY, placeZ) = _worldMap.ResolveMovementGlobal(ch.X, ch.Y, ch.Z, aimX, aimY);
        var tileX = (int)MathF.Floor(placeX);
        var tileY = (int)MathF.Floor(placeY);
        var tileZ = WorldTileTypes.SnapZ(placeZ);

        if (_worldMap.GetTile(ch.ZoneId, tileX, tileY, tileZ) is not null)
        {
            result = new InventoryActionResult(
                false,
                "That ground already has a prop. Face clear soil to plant.",
                BuildInventorySnapshotLocked(player));
            return false;
        }

        var castSeconds = SkillRules.ResolveActionCastSeconds(
            ch,
            SkillActionKinds.PlantSeed,
            _tuning,
            _skillTuning,
            FloraCatalog.PlantCastSeconds);

        player.PendingAction = new PendingWorldAction
        {
            Kind = PendingActionKind.Plant,
            Label = $"Planting {def.Name}",
            TotalSeconds = castSeconds,
            RemainingSeconds = castSeconds,
            ZoneId = ch.ZoneId,
            AnchorX = tileX + 0.5f,
            AnchorY = tileY + 0.5f,
            AnchorZ = tileZ,
            MaxReach = FloraCatalog.PlantReach + 0.75f,
            TargetX = tileX,
            TargetY = tileY,
            TargetZ = tileZ,
            PreferredContainerId = container.Id,
            PreferredItemId = item.Id,
            PlantSeedItemId = def.Id,
            PlantTileType = plantedType
        };

        result = new InventoryActionResult(
            true,
            $"Planting {def.Name}… ({castSeconds:0.0}s).",
            BuildInventorySnapshotLocked(player));
        return true;
    }

    private void CompletePendingPlantLocked(SimulatedPlayer player, PendingWorldAction pending)
    {
        var ch = player.Character;
        if (string.IsNullOrWhiteSpace(pending.PlantSeedItemId) ||
            string.IsNullOrWhiteSpace(pending.PlantTileType))
        {
            return;
        }

        InventoryContainer? source = null;
        if (pending.PreferredContainerId is Guid preferredId)
        {
            source = FindAccessibleContainerRecordLocked(ch.Id, preferredId);
        }

        source ??= EnsurePersonalContainersLocked(ch.Id)
            .FirstOrDefault(c => c.Items.Any(i =>
                string.Equals(i.ItemDefinitionId, pending.PlantSeedItemId, StringComparison.OrdinalIgnoreCase)));

        var seedItem = source?.Items.FirstOrDefault(i =>
            pending.PreferredItemId is Guid prefItem
                ? i.Id == prefItem &&
                  string.Equals(i.ItemDefinitionId, pending.PlantSeedItemId, StringComparison.OrdinalIgnoreCase)
                : string.Equals(i.ItemDefinitionId, pending.PlantSeedItemId, StringComparison.OrdinalIgnoreCase));

        if (source is null || seedItem is null || seedItem.Quantity < 1 ||
            !string.Equals(seedItem.ItemDefinitionId, pending.PlantSeedItemId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (_worldMap.GetTile(pending.ZoneId, pending.TargetX, pending.TargetY, pending.TargetZ) is not null)
        {
            return;
        }

        seedItem.Quantity -= 1;
        if (seedItem.Quantity <= 0)
        {
            source.Items.Remove(seedItem);
            ReindexSlots(source);
        }

        source.UpdatedAt = DateTime.UtcNow;
        _dirtyContainerIds.Add(source.Id);
        var maxHp = WorldTileTypes.GetDefaultMaxHealth(pending.PlantTileType);
        var startHp = MathF.Max(8f, MathF.Round(maxHp * FloraCatalog.PlantedHealthFraction(pending.PlantTileType), 1));
        var placed = _worldMap.SetTile(
            pending.ZoneId,
            pending.TargetX,
            pending.TargetY,
            pending.TargetZ,
            pending.PlantTileType,
            health: startHp,
            maxHealth: maxHp);
        if (placed is not null)
        {
            _dirtyUpsertedTiles.Add(placed);
            QueueTileUpsertLocked(placed);
            if (WorldTileTypes.IsAuraFlora(pending.PlantTileType))
            {
                SyncAuraFloraSourcesLocked();
            }
        }

        GrantSkillXpLocked(player, SkillActionKinds.PlantSeed, difficultyScale: 1f);
        player.IsDirtyForPersistence = true;
    }

    private string? GetEquippedWeaponItemIdLocked(SimulatedPlayer player)
    {
        var equipment = EnsureEquipmentContainerLocked(player.Character.Id);
        foreach (var item in equipment.Items)
        {
            if (_itemCatalog.TryGetValue(item.ItemDefinitionId, out var def) &&
                string.Equals(def.EquipSlot, EquipSlots.Weapon, StringComparison.OrdinalIgnoreCase))
            {
                return def.Id;
            }
        }

        return null;
    }

    private bool TryBeginTillCastLocked(
        SimulatedPlayer player,
        string actionLabel,
        float actionRange,
        float? explicitCastSeconds,
        float dirX,
        float dirY,
        string toolItemId,
        out InventoryActionResult result)
    {
        var ch = player.Character;
        if (player.PendingAction is { RemainingSeconds: > 0f })
        {
            result = new InventoryActionResult(
                false,
                $"Busy: {player.PendingAction.Label} ({player.PendingAction.RemainingSeconds:0.0}s left).",
                BuildInventorySnapshotLocked(player));
            return false;
        }

        var targetX = (int)MathF.Round(ch.X + dirX * MathF.Max(1f, actionRange));
        var targetY = (int)MathF.Round(ch.Y + dirY * MathF.Max(1f, actionRange));
        var currentZ = _worldMap.GetTerrainVertexZ(ch.ZoneId, targetX, targetY);
        var duration = SkillRules.ResolveActionCastSeconds(
            ch,
            SkillActionKinds.Till,
            _tuning,
            _skillTuning,
            explicitCastSeconds);
        var label = $"{actionLabel} ({targetX}, {targetY})";
        player.PendingAction = new PendingWorldAction
        {
            Kind = PendingActionKind.Till,
            Label = label,
            TotalSeconds = duration,
            RemainingSeconds = duration,
            ZoneId = ch.ZoneId,
            AnchorX = targetX + 0.5f,
            AnchorY = targetY + 0.5f,
            AnchorZ = currentZ,
            MaxReach = MathF.Max(actionRange + 0.75f, InventoryRules.WorldContainerReachDistance),
            TargetX = targetX,
            TargetY = targetY,
            TargetZ = currentZ,
            BaseDirtGain = ResourceDropRules.DirtPerSculptStep,
            ToolItemDefinitionId = toolItemId
        };

        ch.LastSeenAt = DateTime.UtcNow;
        result = new InventoryActionResult(
            true,
            $"{label}… ({duration:0.0}s)",
            BuildInventorySnapshotLocked(player));
        return true;
    }

    private void CompletePendingTillLocked(SimulatedPlayer player, PendingWorldAction pending)
    {
        var ch = player.Character;
        var sculpt = _worldMap.SculptTerrain(
            pending.ZoneId,
            pending.TargetX,
            pending.TargetY,
            TerrainSculptModes.Lower,
            pending.TargetZ);
        foreach (var v in sculpt.Upserted)
        {
            _dirtyTerrainVertices.Add(v);
        }
        if (sculpt.Upserted.Count > 0)
        {
            _worldGeometryVersion++;
        }

        var dirtGained = Math.Max(1, pending.BaseDirtGain);
        dirtGained = SkillRules.ScaleYieldQuantity(ch, SkillActionKinds.Till, dirtGained, _tuning, _skillTuning);
        InventoryForLocked(player).TryDeposit(
            ResourceDropRules.DirtId,
            dirtGained,
            dropX: pending.TargetX + 0.5f,
            dropY: pending.TargetY + 0.5f,
            dropZ: pending.TargetZ);

        GrantSkillXpLocked(player, SkillActionKinds.Till);
        ch.LastSeenAt = DateTime.UtcNow;
        player.IsDirtyForPersistence = true;
        player.ItemActionCooldownRemaining = MathF.Max(player.ItemActionCooldownRemaining, 0.35f);
    }

    private bool TryBeginHarvestCastLocked(
        SimulatedPlayer player,
        string actionLabel,
        float actionRange,
        float? explicitCastSeconds,
        float dirX,
        float dirY,
        string toolItemId,
        out InventoryActionResult result)
    {
        var ch = player.Character;
        if (player.PendingAction is { RemainingSeconds: > 0f })
        {
            result = new InventoryActionResult(
                false,
                $"Busy: {player.PendingAction.Label} ({player.PendingAction.RemainingSeconds:0.0}s left).",
                BuildInventorySnapshotLocked(player));
            return false;
        }

        var (_, hitTile, _, _, _) =
            TraceRayImpactGlobalLocked(ch.ZoneId, ch.X, ch.Y, ch.Z, dirX, dirY, actionRange);
        if (hitTile is null || !IsHarvestableCrop(hitTile.TileType))
        {
            result = new InventoryActionResult(
                false,
                "No grain or soft crop within reach to harvest.",
                BuildInventorySnapshotLocked(player));
            return false;
        }

        var duration = SkillRules.ResolveActionCastSeconds(
            ch,
            SkillActionKinds.HarvestCrop,
            _tuning,
            _skillTuning,
            explicitCastSeconds);
        var label = $"{actionLabel} {hitTile.TileType}";
        player.PendingAction = new PendingWorldAction
        {
            Kind = PendingActionKind.Harvest,
            Label = label,
            TotalSeconds = duration,
            RemainingSeconds = duration,
            ZoneId = hitTile.ZoneId,
            AnchorX = hitTile.TileX + 0.5f,
            AnchorY = hitTile.TileY + 0.5f,
            AnchorZ = hitTile.Z,
            MaxReach = MathF.Max(actionRange + 0.75f, InventoryRules.WorldContainerReachDistance),
            TargetX = hitTile.TileX,
            TargetY = hitTile.TileY,
            TargetZ = hitTile.Z,
            ToolItemDefinitionId = toolItemId
        };

        ch.LastSeenAt = DateTime.UtcNow;
        result = new InventoryActionResult(
            true,
            $"{label}… ({duration:0.0}s)",
            BuildInventorySnapshotLocked(player));
        return true;
    }

    private static bool IsHarvestableCrop(string? tileType)
    {
        var type = WorldTileTypes.Normalize(tileType);
        return type is WorldTileTypes.GrainCrop or WorldTileTypes.Herb or WorldTileTypes.Flower;
    }

    private void CompletePendingHarvestLocked(SimulatedPlayer player, PendingWorldAction pending)
    {
        var tile = _worldMap.GetTile(pending.ZoneId, pending.TargetX, pending.TargetY, pending.TargetZ);
        if (tile is null || !IsHarvestableCrop(tile.TileType))
        {
            return;
        }

        var tileType = tile.TileType;
        if (!_worldMap.RemoveTile(pending.ZoneId, pending.TargetX, pending.TargetY, pending.TargetZ))
        {
            return;
        }

        _dirtyDeletedTiles.Add((pending.ZoneId, pending.TargetX, pending.TargetY, pending.TargetZ));
        QueueTileDeleteLocked(pending.ZoneId, pending.TargetX, pending.TargetY, pending.TargetZ);
        var drops = ResourceDropRules.GetDrops(
            tileType,
            pending.TargetX,
            pending.TargetY,
            AuraAspects.Life,
            pending.ToolItemDefinitionId);
        var inv = InventoryForLocked(player);
        var offset = 0;
        foreach (var drop in drops)
        {
            var qty = SkillRules.ScaleYieldQuantity(
                player.Character,
                SkillActionKinds.HarvestCrop,
                drop.Quantity,
                _tuning,
                _skillTuning);
            inv.TryDeposit(
                drop.ItemId,
                qty,
                dropX: pending.TargetX + 0.45f + offset * 0.3f,
                dropY: pending.TargetY + 0.55f,
                dropZ: pending.TargetZ);
            offset++;
        }

        GrantSkillXpLocked(player, SkillActionKinds.HarvestCrop);
        player.Character.LastSeenAt = DateTime.UtcNow;
        player.IsDirtyForPersistence = true;
        player.ItemActionCooldownRemaining = MathF.Max(player.ItemActionCooldownRemaining, 0.4f);
    }

    private bool TryBeginButcherCastLocked(
        SimulatedPlayer player,
        string actionLabel,
        float actionRange,
        float? explicitCastSeconds,
        string toolItemId,
        out InventoryActionResult result)
    {
        var ch = player.Character;
        if (player.PendingAction is { RemainingSeconds: > 0f })
        {
            result = new InventoryActionResult(
                false,
                $"Busy: {player.PendingAction.Label} ({player.PendingAction.RemainingSeconds:0.0}s left).",
                BuildInventorySnapshotLocked(player));
            return false;
        }

        if (!InventoryForLocked(player).Has(ResourceDropRules.AnimalCarcassId, 1))
        {
            result = new InventoryActionResult(
                false,
                "No Animal Carcass in reach to butcher. Wildlife loot will drop these later.",
                BuildInventorySnapshotLocked(player));
            return false;
        }

        var duration = SkillRules.ResolveActionCastSeconds(
            ch,
            SkillActionKinds.Butcher,
            _tuning,
            _skillTuning,
            explicitCastSeconds);
        var label = actionLabel;
        player.PendingAction = new PendingWorldAction
        {
            Kind = PendingActionKind.Butcher,
            Label = label,
            TotalSeconds = duration,
            RemainingSeconds = duration,
            ZoneId = ch.ZoneId,
            AnchorX = ch.X,
            AnchorY = ch.Y,
            AnchorZ = ch.Z,
            MaxReach = MathF.Max(actionRange + 1.5f, InventoryRules.WorldContainerReachDistance),
            ToolItemDefinitionId = toolItemId
        };

        ch.LastSeenAt = DateTime.UtcNow;
        result = new InventoryActionResult(
            true,
            $"{label}… ({duration:0.0}s)",
            BuildInventorySnapshotLocked(player));
        return true;
    }

    private void CompletePendingButcherLocked(SimulatedPlayer player, PendingWorldAction pending)
    {
        var inv = InventoryForLocked(player);
        if (!inv.TrySpend(ResourceDropRules.AnimalCarcassId, 1).Success)
        {
            return;
        }

        var drops = SacredBeastRules.MundaneButcherLoot();
        var offset = 0;
        foreach (var drop in drops)
        {
            var qty = SkillRules.ScaleYieldQuantity(
                player.Character,
                SkillActionKinds.Butcher,
                drop.Quantity,
                _tuning,
                _skillTuning);
            // Preferred butchering knife already required to start; small quality bump via Yield skill.
            inv.TryDeposit(
                drop.ItemId,
                qty,
                dropX: player.Character.X + 0.3f + offset * 0.25f,
                dropY: player.Character.Y + 0.3f,
                dropZ: player.Character.Z);
            offset++;
        }

        GrantSkillXpLocked(player, SkillActionKinds.Butcher);
        player.Character.LastSeenAt = DateTime.UtcNow;
        player.IsDirtyForPersistence = true;
        player.ItemActionCooldownRemaining = MathF.Max(player.ItemActionCooldownRemaining, 0.45f);
    }

    /// <summary>
    /// Lead Rope: take the lead on nearby livestock (shared follow stepper) or release a led animal in place.
    /// </summary>
    private bool TryLeadLivestockLocked(SimulatedPlayer player, float range, out string message)
    {
        var ch = player.Character;
        var reach = MathF.Max(range, InventoryRules.WorldContainerReachDistance);

        // Prefer releasing the animal already following this player.
        InventoryContainer? following = null;
        foreach (var c in _worldContainers.Values)
        {
            if (DomesticAnimalCatalog.IsLivestock(c) &&
                c.IsFollowing &&
                c.OwnerCharacterId == ch.Id &&
                string.Equals(c.ZoneId, ch.ZoneId, StringComparison.OrdinalIgnoreCase))
            {
                following = c;
                break;
            }
        }

        if (following is not null)
        {
            following.IsFollowing = false;
            following.UpdatedAt = DateTime.UtcNow;
            _dirtyContainerIds.Add(following.Id);
            message = $"Released {following.Name} at ({following.X:F1}, {following.Y:F1}).";
            return true;
        }

        InventoryContainer? best = null;
        var bestDist = float.MaxValue;
        foreach (var c in _worldContainers.Values)
        {
            if (!DomesticAnimalCatalog.IsLivestock(c) ||
                c.IsFollowing ||
                !string.Equals(c.ZoneId, ch.ZoneId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var dx = c.X - ch.X;
            var dy = c.Y - ch.Y;
            var dist = MathF.Sqrt(dx * dx + dy * dy);
            if (dist > reach || MathF.Abs(c.Z - ch.Z) > InventoryRules.WorldContainerMaxVerticalDelta)
            {
                continue;
            }

            if (dist < bestDist)
            {
                bestDist = dist;
                best = c;
            }
        }

        if (best is null)
        {
            message = "No livestock within reach to lead. Stand near a chicken, sheep, goat, or cow.";
            return false;
        }

        best.IsFollowing = true;
        best.OwnerCharacterId = ch.Id;
        best.UpdatedAt = DateTime.UtcNow;
        _dirtyContainerIds.Add(best.Id);
        message = $"{best.Name} is following you on the rope.";
        return true;
    }

    /// <summary>
    /// Hitch livestock to a nearby Hitch Post (parks them; shared follow code stays idle while parked).
    /// </summary>
    private bool TryHitchLivestockToPostLocked(SimulatedPlayer player, float range, out string message)
    {
        var ch = player.Character;
        var reach = MathF.Max(range, InventoryRules.WorldContainerReachDistance);

        WorldTile? post = null;
        var bestPostScore = float.MaxValue;
        foreach (var tile in _worldMap.GetTilesInRadius(
                     ch.ZoneId,
                     ch.X,
                     ch.Y,
                     ch.Z,
                     reach,
                     InventoryRules.WorldContainerMaxVerticalDelta))
        {
            if (!string.Equals(tile.TileType, WorldTileTypes.HitchPost, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var dx = (tile.TileX + 0.5f) - ch.X;
            var dy = (tile.TileY + 0.5f) - ch.Y;
            var dist = dx * dx + dy * dy;
            if (dist < bestPostScore)
            {
                bestPostScore = dist;
                post = tile;
            }
        }

        if (post is null)
        {
            message = "No Hitch Post within reach. Build one with a hammer (Cut Wood) or find a farm post.";
            return false;
        }

        // Prefer the animal already on your lead, else nearest livestock in reach.
        InventoryContainer? animal = null;
        foreach (var c in _worldContainers.Values)
        {
            if (DomesticAnimalCatalog.IsLivestock(c) &&
                c.IsFollowing &&
                c.OwnerCharacterId == ch.Id &&
                string.Equals(c.ZoneId, ch.ZoneId, StringComparison.OrdinalIgnoreCase))
            {
                animal = c;
                break;
            }
        }

        if (animal is null)
        {
            var bestDist = float.MaxValue;
            foreach (var c in _worldContainers.Values)
            {
                if (!DomesticAnimalCatalog.IsLivestock(c) ||
                    !string.Equals(c.ZoneId, ch.ZoneId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var dx = c.X - ch.X;
                var dy = c.Y - ch.Y;
                var dist = MathF.Sqrt(dx * dx + dy * dy);
                if (dist > reach || MathF.Abs(c.Z - ch.Z) > InventoryRules.WorldContainerMaxVerticalDelta)
                {
                    continue;
                }

                if (dist < bestDist)
                {
                    bestDist = dist;
                    animal = c;
                }
            }
        }

        if (animal is null)
        {
            message = "No livestock to hitch. Lead one with the rope first, or stand beside a free animal.";
            return false;
        }

        animal.IsFollowing = false;
        animal.OwnerCharacterId = ch.Id;
        animal.X = MathF.Round(post.TileX + 0.55f, 3);
        animal.Y = MathF.Round(post.TileY + 0.45f, 3);
        animal.Z = MathF.Round(post.Z, 3);
        animal.UpdatedAt = DateTime.UtcNow;
        _dirtyContainerIds.Add(animal.Id);
        SyncLivestockAuraLocked(animal);
        message = $"Hitched {animal.Name} to the Hitch Post.";
        return true;
    }

    /// <summary>
    /// Places an Armed Snare ground pile ahead of the player (Trapping practice; catch loop later).
    /// </summary>
    private bool TrySetSnareLocked(SimulatedPlayer player, float range, string toolItemId, out string message)
    {
        var ch = player.Character;
        if (!_itemCatalog.TryGetValue(ValleyCraftExpansionCatalog.ArmedSnareId, out var snareDef))
        {
            message = "Armed snare definition missing.";
            return false;
        }

        var facingLen = MathF.Sqrt(player.FacingX * player.FacingX + player.FacingY * player.FacingY);
        var fx = facingLen > 0.0001f ? player.FacingX / facingLen : 0f;
        var fy = facingLen > 0.0001f ? player.FacingY / facingLen : 1f;
        var placeDist = Math.Clamp(range * 0.55f, 0.8f, 2.0f);
        var targetX = ch.X + fx * placeDist;
        var targetY = ch.Y + fy * placeDist;
        var (placeX, placeY, placeZ) = _worldMap.ResolveMovementGlobal(ch.X, ch.Y, ch.Z, targetX, targetY);

        var now = DateTime.UtcNow;
        var groundId = Guid.NewGuid();
        var ground = new InventoryContainer
        {
            Id = groundId,
            OwnerCharacterId = ch.Id,
            ContainerType = ContainerTypes.GroundItem,
            Name = snareDef.Name,
            MaxSlots = 1,
            MaxWeight = 20f,
            MaxItemBulk = 10,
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
                    ItemDefinitionId = ValleyCraftExpansionCatalog.ArmedSnareId,
                    Quantity = 1,
                    SlotIndex = 0,
                    UpdatedAt = now
                }
            ]
        };

        _worldContainers[ground.Id] = ground;
        _dirtyContainerIds.Add(ground.Id);
        SyncGroundItemAuraLocked(ground);
        _ = toolItemId; // reserved for preferred-tool soft gates later
        message = $"Armed a snare at ({placeX:F1}, {placeY:F1}). Catch loop expands later — Trapping XP granted.";
        return true;
    }

    /// <summary>
    /// Bridle nearby livestock onto the shared follow path (Riding practice; full mounts later).
    /// </summary>
    private bool TryBridleLivestockLocked(SimulatedPlayer player, float range, out string message)
    {
        var ch = player.Character;
        var reach = Math.Clamp(range, 1.5f, 4.0f);

        InventoryContainer? best = null;
        var bestDist = float.MaxValue;
        foreach (var c in _worldContainers.Values)
        {
            if (!DomesticAnimalCatalog.IsLivestock(c) ||
                !string.Equals(c.ZoneId, ch.ZoneId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var dx = c.X - ch.X;
            var dy = c.Y - ch.Y;
            var dist = MathF.Sqrt(dx * dx + dy * dy);
            if (dist > reach || MathF.Abs(c.Z - ch.Z) > InventoryRules.WorldContainerMaxVerticalDelta)
            {
                continue;
            }

            if (dist < bestDist)
            {
                bestDist = dist;
                best = c;
            }
        }

        if (best is null)
        {
            message = "No livestock in reach to bridle. Stand beside a chicken, sheep, goat, or cow.";
            return false;
        }

        if (best.IsFollowing && best.OwnerCharacterId == ch.Id)
        {
            best.IsFollowing = false;
            best.UpdatedAt = DateTime.UtcNow;
            _dirtyContainerIds.Add(best.Id);
            SyncLivestockAuraLocked(best);
            message = $"Released {best.Name} from the bridle (parked).";
            return true;
        }

        best.IsFollowing = true;
        best.OwnerCharacterId = ch.Id;
        best.UpdatedAt = DateTime.UtcNow;
        _dirtyContainerIds.Add(best.Id);
        SyncLivestockAuraLocked(best);
        message = $"Bridled {best.Name} — they follow on the shared hauler path. Full mounts later.";
        return true;
    }

    private void SyncLivestockAuraLocked(InventoryContainer container)
    {
        if (!DomesticAnimalCatalog.IsLivestock(container))
        {
            return;
        }

        var emission = ValleyCraftExpansionCatalog.AuraEmissionForHauler(container.HaulerProfile);
        if (emission is null)
        {
            _auraField.RemoveSource(container.Id);
            return;
        }

        var (aspect, strength) = emission.Value;
        if (!AuraAspects.IsValidWorldAura(aspect) || strength <= 0f)
        {
            _auraField.RemoveSource(container.Id);
            return;
        }

        var zoneId = string.IsNullOrWhiteSpace(container.ZoneId) ? "StartingValley_Center" : container.ZoneId;
        var relativeZ = container.Z - _worldMap.GetTerrainHeightGlobal(container.X, container.Y);
        var source = new WorldAuraSource
        {
            Id = container.Id,
            ZoneId = zoneId,
            Name = container.Name,
            SourceKind = "AuraLivestock",
            X = container.X,
            Y = container.Y,
            Z = relativeZ,
            Aspect = AuraAspects.Normalize(aspect),
            PeakDensity = Math.Clamp(0.50f + strength * 0.55f, 0.45f, 2.4f),
            PeakAmount = Math.Clamp(220f + strength * 160f, 140f, 900f),
            Radius = Math.Clamp(2.8f + strength * 1.4f, 2.4f, 6.5f),
            RegenPerSecond = Math.Clamp(0.55f + strength * 1.1f, 0.4f, 5.0f),
            IsActive = true,
            UpdatedAt = DateTime.UtcNow
        };
        _auraField.UpsertSource(source);
    }

    private void CompletePendingRepairLocked(SimulatedPlayer player, PendingWorldAction pending)
    {
        var tile = FindRepairTargetTileLocked(pending);
        if (tile is null || tile.Health >= tile.MaxHealth - 0.05f || pending.MaterialId is null)
        {
            return;
        }

        InventoryContainer? preferredContainer = null;
        InventoryItem? preferredItem = null;
        if (pending.PreferredContainerId is Guid containerId && pending.PreferredItemId is Guid itemId)
        {
            preferredContainer = FindAccessibleContainerRecordLocked(player.Character.Id, containerId);
            preferredItem = preferredContainer?.Items.FirstOrDefault(i => i.Id == itemId);
        }

        if (!TryApplyRepairLocked(
            player,
            tile,
            pending.MaterialId,
            preferredContainer,
            preferredItem,
            out _,
            out _,
            out _))
        {
            return;
        }

        var hammer = FindEquippedRepairToolLocked(player.Character.Id);
        if (hammer is not null)
        {
            player.ItemActionCooldownRemaining = MathF.Max(
                player.ItemActionCooldownRemaining,
                hammer.Value.Action.CooldownSeconds);
        }
    }

    private WorldTile? FindRepairTargetTileLocked(PendingWorldAction pending)
    {
        var nearby = _worldMap.GetTilesInRadius(
            pending.ZoneId,
            pending.TargetX + 0.5f,
            pending.TargetY + 0.5f,
            pending.TargetZ,
            0.2f,
            0.2f);
        return nearby.FirstOrDefault(t =>
            t.TileX == pending.TargetX &&
            t.TileY == pending.TargetY &&
            MathF.Abs(t.Z - pending.TargetZ) < 0.02f);
    }

    private (InventoryItem Item, ItemDefinition Def, ItemActionSpec Action)? FindEquippedRepairToolLocked(Guid characterId)
    {
        var equipment = EnsureEquipmentContainerLocked(characterId);
        foreach (var item in equipment.Items)
        {
            if (!_itemCatalog.TryGetValue(item.ItemDefinitionId, out var def))
            {
                continue;
            }

            var repair = ItemActionCatalog.Parse(def.ActionsJson)
                .FirstOrDefault(a => string.Equals(a.Kind, ItemActionKinds.Repair, StringComparison.OrdinalIgnoreCase));
            if (repair is not null)
            {
                return (item, def, repair);
            }
        }

        return null;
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

        var inv = InventoryForLocked(player);
        if (!inv.Has(materialId))
        {
            var name = _itemCatalog.TryGetValue(materialId, out var missing) ? missing.Name : materialId;
            result = new InventoryActionResult(
                false,
                $"You need {name} in your bags, hitching cart/pack, or nearby piles to repair that.",
                BuildInventorySnapshotLocked(player));
            modifiedContainer = null;
            repairedTile = null;
            return false;
        }

        var repairKind = ResourceDropRules.RepairSkillActionForMaterial(materialId);
        var healAmount = SkillRules.ScaleQualityAmount(
            ch,
            repairKind,
            ResourceDropRules.RepairHealthPerItem,
            _tuning,
            _skillTuning);

        if (!_worldMap.TryRestoreTileHealth(tile.ZoneId, tile.TileX, tile.TileY, tile.Z, healAmount, out repairedTile) ||
            repairedTile is null)
        {
            result = new InventoryActionResult(false, "That structure is already in good repair.", BuildInventorySnapshotLocked(player));
            modifiedContainer = null;
            repairedTile = null;
            return false;
        }

        _dirtyUpsertedTiles.Add(repairedTile);
        QueueTileUpsertLocked(repairedTile);
        var spend = inv.TrySpend(materialId, 1);
        if (!spend.Success)
        {
            result = new InventoryActionResult(false, spend.Message, BuildInventorySnapshotLocked(player));
            modifiedContainer = null;
            return false;
        }

        GrantSkillXpLocked(player, repairKind);
        ch.LastSeenAt = DateTime.UtcNow;
        player.IsDirtyForPersistence = true;

        var materialName = _itemCatalog.TryGetValue(materialId, out var usedDef) ? usedDef.Name : materialId;
        modifiedContainer = spend.ContainerId is Guid spentId
            ? FindAccessibleContainerRecordLocked(ch.Id, spentId)?.Clone()
            : null;
        result = new InventoryActionResult(
            true,
            $"Used 1× {materialName} to repair the {tile.TileType} ({MathF.Round(repairedTile.Health, 0):0}/{MathF.Round(repairedTile.MaxHealth, 0):0} HP).",
            BuildInventorySnapshotLocked(player));
        return true;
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

    private void SpawnDestructionLootLocked(
        WorldTile destroyed,
        string? attackAspect = null,
        SimulatedPlayer? striker = null)
    {
        if (WorldTileTypes.IsAuraFlora(destroyed.TileType))
        {
            _auraField.RemoveSource(destroyed.Id);
        }

        var toolId = striker is not null ? GetEquippedWeaponItemIdLocked(striker) : null;
        var drops = ResourceDropRules.GetDrops(
            destroyed.TileType,
            destroyed.TileX,
            destroyed.TileY,
            attackAspect,
            toolId);
        var actionKind = SkillRules.DestructionActionKindForTile(destroyed.TileType);
        var offset = 0;
        var pickupParts = new List<string>();
        foreach (var drop in drops)
        {
            var qty = drop.Quantity;
            if (striker is not null && actionKind is not null)
            {
                qty = SkillRules.ScaleYieldQuantity(
                    striker.Character,
                    actionKind,
                    qty,
                    _tuning,
                    _skillTuning);
            }
            else if (_tuning.LootDropRateMultiplier is > 0f and not 1f)
            {
                qty = Math.Max(1, (int)MathF.Round(qty * _tuning.LootDropRateMultiplier));
            }

            var x = destroyed.TileX + 0.45f + offset * 0.35f;
            var y = destroyed.TileY + 0.55f;
            if (striker is not null)
            {
                DepositAutoLootLocked(striker, drop.ItemId, qty, x, y, destroyed.Z, pickupParts);
            }
            else
            {
                SpawnGroundStackLocked(destroyed.ZoneId, x, y, destroyed.Z, drop.ItemId, qty);
            }

            offset++;
        }

        if (striker is not null)
        {
            EnqueuePickupToastLocked(striker, pickupParts);
            if (actionKind is not null)
            {
                GrantSkillXpLocked(striker, actionKind);
                striker.IsDirtyForPersistence = true;
            }
        }
    }

    /// <summary>
    /// Kill loot for a defeated NPC: vacuum into the killer's bags (with toast) or pile at the corpse.
    /// </summary>
    private void SpawnNpcKillLootLocked(NpcActor npc, SimulatedPlayer? killer)
    {
        var drops = NpcLootRules.GetKillDrops(npc);
        if (drops.Count == 0)
        {
            return;
        }

        var pickupParts = new List<string>();
        var offset = 0;
        foreach (var drop in drops)
        {
            var qty = drop.Quantity;
            if (_tuning.LootDropRateMultiplier is > 0f and not 1f)
            {
                qty = Math.Max(1, (int)MathF.Round(qty * _tuning.LootDropRateMultiplier));
            }

            var x = npc.X + 0.2f + offset * 0.3f;
            var y = npc.Y + 0.15f;
            if (killer is not null)
            {
                DepositAutoLootLocked(killer, drop.ItemId, qty, x, y, npc.Z, pickupParts);
            }
            else
            {
                SpawnGroundStackLocked(npc.ZoneId, x, y, npc.Z, drop.ItemId, qty);
            }

            offset++;
        }

        if (killer is not null)
        {
            EnqueuePickupToastLocked(killer, pickupParts);
            killer.IsDirtyForPersistence = true;
        }
    }

    /// <summary>
    /// Deposit loot into bags/hauler (preferred) or ground; records bagged lines for a pickup toast.
    /// </summary>
    private void DepositAutoLootLocked(
        SimulatedPlayer player,
        string itemId,
        int quantity,
        float dropX,
        float dropY,
        float dropZ,
        List<string> pickupParts)
    {
        if (!TryDepositLootLocked(
                player,
                itemId,
                quantity,
                dropX,
                dropY,
                dropZ,
                out _,
                out _,
                out var baggedQuantity,
                out _))
        {
            return;
        }

        if (baggedQuantity <= 0)
        {
            return;
        }

        var name = _itemCatalog.TryGetValue(itemId, out var def) ? def.Name : itemId;
        pickupParts.Add($"{baggedQuantity}× {name}");
    }

    private void EnqueuePickupToastLocked(SimulatedPlayer player, List<string> pickupParts)
    {
        if (pickupParts.Count == 0)
        {
            return;
        }

        EnqueueCelebrationLocked(
            player,
            "LootPickup",
            "Picked up",
            string.Join(", ", pickupParts));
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

    /// <summary>
    /// Places loot into a hitching Cart/Pack Animal first, then personal bags, else a ground pile at the dig site.
    /// </summary>
    private bool TryDepositLootLocked(
        SimulatedPlayer player,
        string itemId,
        int quantity,
        float dropX,
        float dropY,
        float dropZ,
        out InventoryContainer? destination,
        out string message) =>
        TryDepositLootLocked(
            player,
            itemId,
            quantity,
            dropX,
            dropY,
            dropZ,
            out destination,
            out message,
            out _,
            out _);

    private bool TryDepositLootLocked(
        SimulatedPlayer player,
        string itemId,
        int quantity,
        float dropX,
        float dropY,
        float dropZ,
        out InventoryContainer? destination,
        out string message,
        out int baggedQuantity,
        out int groundQuantity)
    {
        destination = null;
        message = "";
        baggedQuantity = 0;
        groundQuantity = 0;
        if (quantity <= 0 || !_itemCatalog.TryGetValue(itemId, out var def))
        {
            message = "Nothing to deposit.";
            return false;
        }

        var remaining = quantity;
        var ch = player.Character;
        var isBurned = player.BurnSecondsRemaining > 0f;
        var isKo = player.RespawnSecondsRemaining > 0f;

        // 1) Hitching mobile haulers in reach
        foreach (var container in _worldContainers.Values
                     .Where(c => c.OwnerCharacterId == ch.Id &&
                                 c.IsFollowing &&
                                 ContainerTypes.IsMobileWorldContainer(c.ContainerType))
                     .OrderBy(c => string.Equals(c.ContainerType, ContainerTypes.Cart, StringComparison.OrdinalIgnoreCase) ? 0 : 1))
        {
            var (avail, _, _) = InventoryRules.EvaluateAvailability(container, ch, isBurned, isKo);
            if (!avail)
            {
                continue;
            }

            while (remaining > 0 &&
                   InventoryRules.ValidateCanPlaceItem(container, def, 1, _itemCatalog).CanPlace)
            {
                var take = Math.Min(remaining, Math.Max(1, def.MaxStack));
                // Cap by what Validate allows in one Add — place one stack chunk at a time.
                while (take > 0 && !InventoryRules.ValidateCanPlaceItem(container, def, take, _itemCatalog).CanPlace)
                {
                    take--;
                }

                if (take <= 0)
                {
                    break;
                }

                AddItemToContainerLocked(container, def, take);
                container.UpdatedAt = DateTime.UtcNow;
                _dirtyContainerIds.Add(container.Id);
                remaining -= take;
                destination ??= container;
            }

            if (remaining <= 0)
            {
                break;
            }
        }

        // 2) Personal containers
        if (remaining > 0)
        {
            var personal = EnsurePersonalContainersLocked(ch.Id);
            string[] order = def.Bulk <= 2
                ? [ContainerTypes.Pockets, ContainerTypes.Backpack, ContainerTypes.Hands]
                : def.Bulk <= 10
                    ? [ContainerTypes.Backpack, ContainerTypes.Hands, ContainerTypes.Soulspace]
                    : [ContainerTypes.Hands];

            foreach (var type in order)
            {
                var container = personal.FirstOrDefault(c =>
                    string.Equals(c.ContainerType, type, StringComparison.OrdinalIgnoreCase));
                if (container is null)
                {
                    continue;
                }

                var (avail, _, _) = InventoryRules.EvaluateAvailability(container, ch, isBurned, isKo);
                if (!avail)
                {
                    continue;
                }

                while (remaining > 0 &&
                       InventoryRules.ValidateCanPlaceItem(container, def, 1, _itemCatalog).CanPlace)
                {
                    var take = Math.Min(remaining, Math.Max(1, def.MaxStack));
                    while (take > 0 && !InventoryRules.ValidateCanPlaceItem(container, def, take, _itemCatalog).CanPlace)
                    {
                        take--;
                    }

                    if (take <= 0)
                    {
                        break;
                    }

                    AddItemToContainerLocked(container, def, take);
                    container.UpdatedAt = DateTime.UtcNow;
                    remaining -= take;
                    destination ??= container;
                }

                if (remaining <= 0)
                {
                    break;
                }
            }
        }

        baggedQuantity = quantity - remaining;

        // 3) Overflow ground pile
        if (remaining > 0)
        {
            SpawnGroundStackLocked(ch.ZoneId, dropX, dropY, dropZ, itemId, remaining);
            groundQuantity = remaining;
            message = destination is null
                ? $"{quantity}× {def.Name} piled on the ground."
                : $"Filled {destination.Name}; overflow piled on the ground.";
            destination ??= _worldContainers.Values
                .Where(c => ContainerTypes.IsGroundItem(c.ContainerType))
                .OrderByDescending(c => c.UpdatedAt)
                .FirstOrDefault();
            return true;
        }

        message = destination is not null
            ? $"Stored {quantity}× {def.Name} in {destination.Name}."
            : $"Stored {quantity}× {def.Name}.";
        return true;
    }

    /// <summary>
    /// Spends material from personal bags, then hitching/nearby carts, then ground piles in range.
    /// Fails without spending if the full quantity is not available.
    /// </summary>
    private bool TryConsumeMaterialInRangeLocked(
        SimulatedPlayer player,
        string itemId,
        int quantity,
        float range,
        out InventoryContainer? source,
        out string? error)
    {
        source = null;
        error = null;
        if (quantity <= 0)
        {
            return true;
        }

        if (!_itemCatalog.TryGetValue(itemId, out var def))
        {
            error = $"Unknown material '{itemId}'.";
            return false;
        }

        var ch = player.Character;
        var isBurned = player.BurnSecondsRemaining > 0f;
        var isKo = player.RespawnSecondsRemaining > 0f;
        var candidates = CollectMaterialSourcesInRangeLocked(player, itemId, range);
        var available = candidates.Sum(c =>
            c.Items.Where(i => string.Equals(i.ItemDefinitionId, itemId, StringComparison.OrdinalIgnoreCase))
                .Sum(i => i.Quantity));
        if (available < quantity)
        {
            error = $"Need {quantity}× {def.Name} in reach (bags, cart/pack, or ground piles). Have {available}.";
            return false;
        }

        var needed = quantity;
        foreach (var container in candidates)
        {
            var stacks = container.Items
                .Where(i => string.Equals(i.ItemDefinitionId, itemId, StringComparison.OrdinalIgnoreCase) && i.Quantity > 0)
                .OrderByDescending(i => i.Quantity)
                .ToList();
            foreach (var stack in stacks)
            {
                var take = Math.Min(needed, stack.Quantity);
                stack.Quantity -= take;
                stack.UpdatedAt = DateTime.UtcNow;
                needed -= take;
                if (stack.Quantity <= 0)
                {
                    container.Items.Remove(stack);
                }

                container.UpdatedAt = DateTime.UtcNow;
                source ??= container;
                if (needed <= 0)
                {
                    break;
                }
            }

            if (ContainerTypes.IsGroundItem(container.ContainerType) && container.Items.Count == 0)
            {
                _worldContainers.Remove(container.Id);
                _dirtyContainerIds.Remove(container.Id);
                _pendingDeletedContainerIds.Add(container.Id);
                _auraField.RemoveSource(container.Id);
            }
            else
            {
                ReindexSlots(container);
                _dirtyContainerIds.Add(container.Id);
            }

            if (needed <= 0)
            {
                return true;
            }
        }

        error = $"Need {quantity}× {def.Name} in reach.";
        return false;
    }

    private List<InventoryContainer> CollectMaterialSourcesInRangeLocked(
        SimulatedPlayer player,
        string itemId,
        float range)
    {
        var ch = player.Character;
        var isBurned = player.BurnSecondsRemaining > 0f;
        var isKo = player.RespawnSecondsRemaining > 0f;
        var rangeSq = range * range;
        var results = new List<InventoryContainer>();

        foreach (var container in EnsurePersonalContainersLocked(ch.Id))
        {
            if (ContainerTypes.IsEquipment(container.ContainerType))
            {
                continue;
            }

            var (avail, _, _) = InventoryRules.EvaluateAvailability(container, ch, isBurned, isKo);
            if (!avail)
            {
                continue;
            }

            if (container.Items.Any(i =>
                    string.Equals(i.ItemDefinitionId, itemId, StringComparison.OrdinalIgnoreCase) && i.Quantity > 0))
            {
                results.Add(container);
            }
        }

        // Hitching haulers first (materials available while pulling, even if they trail a bit).
        foreach (var container in _worldContainers.Values
                     .Where(c => c.IsFollowing &&
                                 c.OwnerCharacterId == ch.Id &&
                                 ContainerTypes.IsMobileWorldContainer(c.ContainerType))
                     .OrderBy(c => string.Equals(c.ContainerType, ContainerTypes.Cart, StringComparison.OrdinalIgnoreCase) ? 0 : 1))
        {
            if (!string.Equals(container.ZoneId, ch.ZoneId, StringComparison.OrdinalIgnoreCase) || isKo)
            {
                continue;
            }

            if (container.Items.Any(i =>
                    string.Equals(i.ItemDefinitionId, itemId, StringComparison.OrdinalIgnoreCase) && i.Quantity > 0))
            {
                results.Add(container);
            }
        }

        foreach (var container in _worldContainers.Values)
        {
            if (ContainerTypes.IsGroundItem(container.ContainerType) ||
                (ContainerTypes.IsMobileWorldContainer(container.ContainerType) &&
                 container.IsFollowing &&
                 container.OwnerCharacterId == ch.Id))
            {
                // Ground piles handled below; hitching haulers already added above.
                continue;
            }

            if (container.OwnerCharacterId != ch.Id &&
                !InventoryRules.CanViewerInspectContainer(container, ch.Id))
            {
                continue;
            }

            var (avail, _, _) = InventoryRules.EvaluateAvailability(container, ch, isBurned, isKo);
            if (!avail)
            {
                continue;
            }

            if (container.Items.Any(i =>
                    string.Equals(i.ItemDefinitionId, itemId, StringComparison.OrdinalIgnoreCase) && i.Quantity > 0))
            {
                results.Add(container);
            }
        }

        // Hitching carts first among world containers already included; ground piles last.
        foreach (var container in _worldContainers.Values.Where(c => ContainerTypes.IsGroundItem(c.ContainerType)))
        {
            if (!string.Equals(container.ZoneId, ch.ZoneId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var dx = container.X - ch.X;
            var dy = container.Y - ch.Y;
            if (dx * dx + dy * dy > rangeSq ||
                MathF.Abs(container.Z - ch.Z) > InventoryRules.WorldContainerMaxVerticalDelta)
            {
                continue;
            }

            if (container.Items.Any(i =>
                    string.Equals(i.ItemDefinitionId, itemId, StringComparison.OrdinalIgnoreCase) && i.Quantity > 0))
            {
                results.Add(container);
            }
        }

        return results;
    }

    private bool TryBeginSculptCastLocked(
        SimulatedPlayer player,
        string itemActionKind,
        string actionLabel,
        float actionRange,
        float? explicitCastSeconds,
        float dirX,
        float dirY,
        out InventoryActionResult result)
    {
        var ch = player.Character;
        if (player.PendingAction is { RemainingSeconds: > 0f })
        {
            result = new InventoryActionResult(
                false,
                $"Busy: {player.PendingAction.Label} ({player.PendingAction.RemainingSeconds:0.0}s left).",
                BuildInventorySnapshotLocked(player));
            return false;
        }

        var pendingKind = itemActionKind switch
        {
            ItemActionKinds.Flatten => PendingActionKind.Flatten,
            ItemActionKinds.Raise => PendingActionKind.Raise,
            _ => PendingActionKind.Dig
        };
        var skillKind = pendingKind switch
        {
            PendingActionKind.Flatten => SkillActionKinds.Flatten,
            PendingActionKind.Raise => SkillActionKinds.Raise,
            _ => SkillActionKinds.Dig
        };

        var targetX = (int)MathF.Round(ch.X + dirX * MathF.Max(1f, actionRange));
        var targetY = (int)MathF.Round(ch.Y + dirY * MathF.Max(1f, actionRange));
        var currentZ = _worldMap.GetTerrainVertexZ(ch.ZoneId, targetX, targetY);

        var dirtNeeded = 0;
        var baseDirtGain = 0;
        if (pendingKind == PendingActionKind.Raise)
        {
            dirtNeeded = ResourceDropRules.DirtPerSculptStep;
        }
        else if (pendingKind == PendingActionKind.Dig)
        {
            baseDirtGain = ResourceDropRules.DirtPerSculptStep;
        }
        else
        {
            var flatZ = WorldTileTypes.SnapZ(
                Math.Clamp(currentZ, TerrainHeightmap.MinSculptedZ, TerrainHeightmap.MaxSculptedZ));
            var samples = new List<(float, float)>(9);
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    samples.Add((_worldMap.GetTerrainVertexZ(ch.ZoneId, targetX + dx, targetY + dy), flatZ));
                }
            }

            (baseDirtGain, dirtNeeded) = ResourceDropRules.FlattenDirtExchange(samples);
        }

        // Soft-check materials at start; consume on completion so canceling doesn't spend Dirt.
        if (dirtNeeded > 0 &&
            !InventoryForLocked(player).Has(ResourceDropRules.DirtId, dirtNeeded))
        {
            result = new InventoryActionResult(
                false,
                $"Need {dirtNeeded}× Dirt in reach to {actionLabel.ToLowerInvariant()}.",
                BuildInventorySnapshotLocked(player));
            return false;
        }

        var duration = SkillRules.ResolveActionCastSeconds(
            ch,
            skillKind,
            _tuning,
            _skillTuning,
            explicitCastSeconds);
        var label = $"{actionLabel} ({targetX}, {targetY})";
        var reach = MathF.Max(actionRange + 0.75f, InventoryRules.WorldContainerReachDistance);
        player.PendingAction = new PendingWorldAction
        {
            Kind = pendingKind,
            Label = label,
            TotalSeconds = duration,
            RemainingSeconds = duration,
            ZoneId = ch.ZoneId,
            AnchorX = targetX + 0.5f,
            AnchorY = targetY + 0.5f,
            AnchorZ = currentZ,
            MaxReach = reach,
            TargetX = targetX,
            TargetY = targetY,
            TargetZ = currentZ,
            DirtNeeded = dirtNeeded,
            BaseDirtGain = baseDirtGain
        };

        ch.LastSeenAt = DateTime.UtcNow;
        result = new InventoryActionResult(
            true,
            $"{label}… ({duration:0.0}s)",
            BuildInventorySnapshotLocked(player));
        return true;
    }

    private int CountMaterialInRangeLocked(SimulatedPlayer player, string itemId, float reach) =>
        CollectMaterialSourcesInRangeLocked(player, itemId, reach)
            .Sum(c => c.Items
                .Where(i => string.Equals(i.ItemDefinitionId, itemId, StringComparison.OrdinalIgnoreCase))
                .Sum(i => i.Quantity));

    private void CompletePendingSculptLocked(SimulatedPlayer player, PendingWorldAction pending)
    {
        var ch = player.Character;
        var sculptMode = pending.Kind switch
        {
            PendingActionKind.Flatten => TerrainSculptModes.Flatten,
            PendingActionKind.Raise => TerrainSculptModes.Raise,
            _ => TerrainSculptModes.Lower
        };
        var skillKind = pending.Kind switch
        {
            PendingActionKind.Flatten => SkillActionKinds.Flatten,
            PendingActionKind.Raise => SkillActionKinds.Raise,
            _ => SkillActionKinds.Dig
        };

        var inv = InventoryForLocked(player);
        if (pending.DirtNeeded > 0 &&
            !inv.TrySpend(ResourceDropRules.DirtId, pending.DirtNeeded).Success)
        {
            return;
        }

        var sculpt = _worldMap.SculptTerrain(
            pending.ZoneId,
            pending.TargetX,
            pending.TargetY,
            sculptMode,
            pending.TargetZ);
        foreach (var v in sculpt.Upserted)
        {
            _dirtyTerrainVertices.Add(v);
        }
        if (sculpt.Upserted.Count > 0)
        {
            _worldGeometryVersion++;
        }

        foreach (var other in _players.Values)
        {
            var och = other.Character;
            if (!string.Equals(och.ZoneId, pending.ZoneId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (MathF.Abs(och.X - pending.TargetX) <= 2.2f && MathF.Abs(och.Y - pending.TargetY) <= 2.2f)
            {
                if (!_worldMap.TryFindSupportZGlobal(och.X, och.Y, och.Z, out var adjustedZ))
                {
                    adjustedZ = _worldMap.GetTerrainHeightGlobal(och.X, och.Y);
                }

                och.Z = MathF.Round(adjustedZ, 3);
                other.IsDirtyForPersistence = true;
            }
        }

        var dirtGained = pending.BaseDirtGain;
        if (dirtGained > 0)
        {
            dirtGained = SkillRules.ScaleYieldQuantity(ch, skillKind, dirtGained, _tuning, _skillTuning);
            inv.TryDeposit(
                ResourceDropRules.DirtId,
                dirtGained,
                dropX: pending.TargetX + 0.5f,
                dropY: pending.TargetY + 0.5f,
                dropZ: pending.TargetZ);
        }

        GrantSkillXpLocked(player, skillKind);
        ch.LastSeenAt = DateTime.UtcNow;
        player.IsDirtyForPersistence = true;
        player.ItemActionCooldownRemaining = MathF.Max(player.ItemActionCooldownRemaining, 0.35f);
    }

    private void CompletePendingBuildLocked(SimulatedPlayer player, PendingWorldAction pending)
    {
        if (string.IsNullOrWhiteSpace(pending.BuildTileType) || pending.MaterialId is null)
        {
            return;
        }

        var cost = ResourceDropRules.BuildCostFor(pending.BuildTileType);
        if (cost is null)
        {
            return;
        }

        var ch = player.Character;
        var reach = InventoryRules.WorldContainerReachDistance;
        var existing = _worldMap.GetTilesInRadius(
                pending.ZoneId,
                pending.TargetX + 0.5f,
                pending.TargetY + 0.5f,
                pending.TargetZ,
                0.2f,
                0.2f)
            .FirstOrDefault(t =>
                t.TileX == pending.TargetX &&
                t.TileY == pending.TargetY &&
                MathF.Abs(t.Z - pending.TargetZ) < 0.02f);
        if (existing is not null &&
            !string.Equals(existing.TileType, "Empty", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var inv = InventoryForLocked(player);
        if (!inv.TrySpend(cost.Value.ItemId, cost.Value.Quantity, reach).Success)
        {
            return;
        }

        var placedTile = _worldMap.SetTile(
            pending.ZoneId,
            pending.TargetX,
            pending.TargetY,
            pending.TargetZ,
            WorldTileTypes.Normalize(pending.BuildTileType));
        if (placedTile is null)
        {
            return;
        }

        var buildKind = ResourceDropRules.BuildSkillActionForMaterial(cost.Value.ItemId);
        var quality = SkillRules.ScaleQualityAmount(ch, buildKind, 1f, _tuning, _skillTuning);
        if (quality > 1.01f && placedTile.MaxHealth > 0f)
        {
            placedTile.MaxHealth = MathF.Round(placedTile.MaxHealth * quality, 1);
            placedTile.Health = placedTile.MaxHealth;
        }

        GrantSkillXpLocked(player, buildKind);
        _dirtyUpsertedTiles.Add(placedTile);
        QueueTileUpsertLocked(placedTile);
        ch.LastSeenAt = DateTime.UtcNow;
        player.IsDirtyForPersistence = true;
        player.ItemActionCooldownRemaining = MathF.Max(player.ItemActionCooldownRemaining, 0.45f);
    }

    /// <summary>
    /// Player hammer build: starts a timed cast, then spends stone/wood and places the structure.
    /// </summary>
    public bool TryPlayerBuildTile(
        string connectionId,
        int tileX,
        int tileY,
        float z,
        string tileType,
        out InventoryActionResult result,
        out WorldTile? placedTile,
        out IReadOnlyList<InventoryContainer> modifiedContainers)
    {
        lock (_simLock)
        {
            placedTile = null;
            modifiedContainers = Array.Empty<InventoryContainer>();
            if (!_players.TryGetValue(connectionId, out var player))
            {
                result = new InventoryActionResult(false, "No active character session.", null);
                return false;
            }

            if (player.RespawnSecondsRemaining > 0f)
            {
                result = new InventoryActionResult(false, "Cannot build while knocked out.", BuildInventorySnapshotLocked(player));
                return false;
            }

            if (player.PendingAction is { RemainingSeconds: > 0f })
            {
                result = new InventoryActionResult(
                    false,
                    $"Busy: {player.PendingAction.Label} ({player.PendingAction.RemainingSeconds:0.0}s left).",
                    BuildInventorySnapshotLocked(player));
                return false;
            }

            if (FindEquippedToolWithActionLocked(player.Character.Id, ItemActionKinds.Build) is null)
            {
                result = new InventoryActionResult(false, "Equip an Iron Hammer to build.", BuildInventorySnapshotLocked(player));
                return false;
            }

            var cost = ResourceDropRules.BuildCostFor(tileType);
            if (cost is null)
            {
                result = new InventoryActionResult(
                    false,
                    "Players can build stone/wood walls, floors, railings, and stairs.",
                    BuildInventorySnapshotLocked(player));
                return false;
            }

            var ch = player.Character;
            var snappedZ = WorldTileTypes.SnapZ(z);
            var reach = InventoryRules.WorldContainerReachDistance;
            var dx = (tileX + 0.5f) - ch.X;
            var dy = (tileY + 0.5f) - ch.Y;
            if (dx * dx + dy * dy > reach * reach ||
                MathF.Abs(snappedZ - ch.Z) > InventoryRules.WorldContainerMaxVerticalDelta + 0.6f)
            {
                result = new InventoryActionResult(false, "Move closer to build there.", BuildInventorySnapshotLocked(player));
                return false;
            }

            var existing = _worldMap.GetTilesInRadius(ch.ZoneId, tileX + 0.5f, tileY + 0.5f, snappedZ, 0.2f, 0.2f)
                .FirstOrDefault(t => t.TileX == tileX && t.TileY == tileY && MathF.Abs(t.Z - snappedZ) < 0.02f);
            if (existing is not null &&
                !string.Equals(existing.TileType, "Empty", StringComparison.OrdinalIgnoreCase))
            {
                result = new InventoryActionResult(
                    false,
                    $"That spot already has a {existing.TileType}.",
                    BuildInventorySnapshotLocked(player));
                return false;
            }

            if (!InventoryForLocked(player).Has(cost.Value.ItemId, cost.Value.Quantity, reach))
            {
                var matName = _itemCatalog.TryGetValue(cost.Value.ItemId, out var mat) ? mat.Name : cost.Value.ItemId;
                result = new InventoryActionResult(
                    false,
                    $"Need {cost.Value.Quantity}× {matName} in reach to build that.",
                    BuildInventorySnapshotLocked(player));
                return false;
            }

            var buildKind = ResourceDropRules.BuildSkillActionForMaterial(cost.Value.ItemId);
            var duration = SkillRules.ResolveActionCastSeconds(ch, buildKind, _tuning, _skillTuning);
            var label = $"Building {WorldTileTypes.Normalize(tileType)}";
            player.PendingAction = new PendingWorldAction
            {
                Kind = PendingActionKind.Build,
                Label = label,
                TotalSeconds = duration,
                RemainingSeconds = duration,
                ZoneId = ch.ZoneId,
                AnchorX = tileX + 0.5f,
                AnchorY = tileY + 0.5f,
                AnchorZ = snappedZ,
                MaxReach = reach,
                TargetX = tileX,
                TargetY = tileY,
                TargetZ = snappedZ,
                BuildTileType = WorldTileTypes.Normalize(tileType),
                MaterialId = cost.Value.ItemId,
                DirtNeeded = cost.Value.Quantity
            };

            ch.LastSeenAt = DateTime.UtcNow;
            result = new InventoryActionResult(
                true,
                $"{label}… ({duration:0.0}s)",
                BuildInventorySnapshotLocked(player));
            return true;
        }
    }

    private (InventoryItem Item, ItemDefinition Def, ItemActionSpec Action)? FindEquippedToolWithActionLocked(
        Guid characterId,
        string actionKind)
    {
        var equipment = EnsureEquipmentContainerLocked(characterId);
        foreach (var item in equipment.Items)
        {
            if (!_itemCatalog.TryGetValue(item.ItemDefinitionId, out var def))
            {
                continue;
            }

            var match = ItemActionCatalog.Parse(def.ActionsJson)
                .FirstOrDefault(a => string.Equals(a.Kind, actionKind, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return (item, def, match);
            }
        }

        return null;
    }

    /// <summary>
    /// Locked-session implementation of <see cref="IInventoryAccess"/> — gameplay systems should
    /// take this façade instead of calling Collect/Consume/Deposit helpers directly.
    /// </summary>
    private sealed class PlayerInventoryAccess(TickEngine engine, SimulatedPlayer player) : IInventoryAccess
    {
        public float DefaultReach => InventoryRules.WorldContainerReachDistance;

        public int Count(string itemDefinitionId, float? reach = null) =>
            engine.CountMaterialInRangeLocked(player, itemDefinitionId, reach ?? DefaultReach);

        public InventoryStackHandle? FindStack(string itemDefinitionId, float? reach = null)
        {
            foreach (var container in engine.CollectMaterialSourcesInRangeLocked(
                         player,
                         itemDefinitionId,
                         reach ?? DefaultReach))
            {
                var stack = container.Items.FirstOrDefault(i =>
                    string.Equals(i.ItemDefinitionId, itemDefinitionId, StringComparison.OrdinalIgnoreCase) &&
                    i.Quantity > 0);
                if (stack is not null)
                {
                    return new InventoryStackHandle(
                        container.Id,
                        stack.Id,
                        stack.ItemDefinitionId,
                        stack.Quantity);
                }
            }

            return null;
        }

        public InventoryOpResult TrySpend(string itemDefinitionId, int quantity, float? reach = null)
        {
            if (engine.TryConsumeMaterialInRangeLocked(
                    player,
                    itemDefinitionId,
                    quantity,
                    reach ?? DefaultReach,
                    out var source,
                    out var error))
            {
                var name = engine._itemCatalog.TryGetValue(itemDefinitionId, out var def)
                    ? def.Name
                    : itemDefinitionId;
                return InventoryOpResult.Ok(
                    $"Spent {quantity}× {name}.",
                    source?.Id);
            }

            return InventoryOpResult.Fail(error ?? $"Need {quantity}× {itemDefinitionId}.");
        }

        public InventoryOpResult TryDeposit(
            string itemDefinitionId,
            int quantity,
            float dropX,
            float dropY,
            float dropZ)
        {
            if (engine.TryDepositLootLocked(
                    player,
                    itemDefinitionId,
                    quantity,
                    dropX,
                    dropY,
                    dropZ,
                    out var destination,
                    out var message))
            {
                return InventoryOpResult.Ok(message, destination?.Id);
            }

            return InventoryOpResult.Fail(string.IsNullOrWhiteSpace(message) ? "Deposit failed." : message);
        }
    }
}
