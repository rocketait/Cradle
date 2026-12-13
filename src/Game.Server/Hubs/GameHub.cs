using Game.Core.Models;
using Game.Core.Repositories;
using Game.Core.Simulation;
using Game.Server.Contracts;
using Game.Server.Services;
using Microsoft.AspNetCore.SignalR;

namespace Game.Server.Hubs;

/// <summary>
/// SignalR hub mounted at <c>/gamehub</c> for live server heartbeats, authoritative movement input,
/// world state broadcasts, and player session entry/exit/disconnect flush cleanup.
/// </summary>
public sealed class GameHub : Hub
{
    public const string ServerStatusEvent = "ReceiveServerStatus";
    public const string WorldStateEvent = "ReceiveWorldState";

    private readonly TickEngine _tickEngine;
    private readonly IPlayerRepository _playerRepository;
    private readonly IAccountRepository _accountRepository;
    private readonly IWorldTileRepository _worldTileRepository;
    private readonly IInventoryRepository _inventoryRepository;
    private readonly GameLoop _gameLoop;
    private readonly ClientNetLogStore _clientNetLogStore;
    private readonly ILogger<GameHub> _logger;

    public GameHub(
        TickEngine tickEngine,
        IPlayerRepository playerRepository,
        IAccountRepository accountRepository,
        IWorldTileRepository worldTileRepository,
        IInventoryRepository inventoryRepository,
        GameLoop gameLoop,
        ClientNetLogStore clientNetLogStore,
        ILogger<GameHub> logger)
    {
        _tickEngine = tickEngine;
        _playerRepository = playerRepository;
        _accountRepository = accountRepository;
        _worldTileRepository = worldTileRepository;
        _inventoryRepository = inventoryRepository;
        _gameLoop = gameLoop;
        _clientNetLogStore = clientNetLogStore;
        _logger = logger;
    }

    public override async Task OnConnectedAsync()
    {
        await base.OnConnectedAsync().ConfigureAwait(false);

        // Immediately send current status so clients populate without waiting 1 second.
        await Clients.Caller
            .SendAsync(ServerStatusEvent, _gameLoop.BuildCurrentSnapshot())
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Attaches the chosen character to the live <see cref="TickEngine"/> session and spatial grid,
    /// records an updated <c>LastSeenAt</c>, and pushes an initial <see cref="WorldStateSnapshot"/>.
    /// </summary>
    public async Task<EnterWorldResult> EnterWorld(Guid characterId)
    {
        var character = await _playerRepository.GetByIdAsync(characterId).ConfigureAwait(false);
        if (character is null)
        {
            return new EnterWorldResult(false, "Character not found.", null);
        }

        // If this connection was already in-world with another character, flush its final coordinates first.
        if (_tickEngine.LeaveWorld(Context.ConnectionId, out var previousSession, out var previousCharacter) &&
            previousSession is not null)
        {
            await PersistAndFlushAsync(previousSession.CharacterId, previousCharacter, "SwitchCharacter")
                .ConfigureAwait(false);
        }

        character.LastSeenAt = DateTime.UtcNow;
        _playerRepository.MarkStateUpdated(character);

        // Ensure personal storage containers (Hands, Pockets, Backpack, Soulspace) exist in SQL and hydrate live.
        var personalContainers = await _inventoryRepository
            .EnsurePersonalContainersAsync(character.Id, includeStarterItems: true)
            .ConfigureAwait(false);
        _tickEngine.LoadPersonalContainers(character.Id, personalContainers);

        // Reuse Account.IsAdmin (same flag as /admin and terrain tools) for craft-book visibility.
        var account = await _accountRepository.GetByIdAsync(character.AccountId).ConfigureAwait(false);
        var isAdmin = account?.IsAdmin == true;
        _tickEngine.EnterWorld(Context.ConnectionId, character, isAdmin: isAdmin);

        _logger.LogInformation(
            "Character {CharacterName} ({CharacterId}) entered {ZoneId} at ({X:F1}, {Y:F1}) on {ConnectionId}.",
            character.Name,
            character.Id,
            character.ZoneId,
            character.X,
            character.Y,
            Context.ConnectionId);

        var initialSnapshot = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
        if (initialSnapshot is not null)
        {
            await Clients.Caller.SendAsync(WorldStateEvent, initialSnapshot).ConfigureAwait(false);
        }

        await BroadcastStatusAsync().ConfigureAwait(false);

        return new EnterWorldResult(
            true,
            $"Entered {character.ZoneId} as {character.Name}.",
            character);
    }

    /// <summary>
    /// Lightweight echo endpoint used by clients to measure live round-trip ping/jitter
    /// and detect silent connection drops faster than WebSocket keepalive timeouts.
    /// </summary>
    public long Ping(long clientSentMs) => clientSentMs;

    /// <summary>
    /// Applies the client's High/Mid/Low network budget (send Hz, tile chunk size, drip cadence).
    /// </summary>
    public string SetNetQuality(string quality)
    {
        var applied = _tickEngine.SetNetQuality(Context.ConnectionId, quality);
        return applied.ToString();
    }

    /// <summary>
    /// Persists a client net-diagnostics dump (sent when the player turns Log OFF) under logs/net-client/.
    /// </summary>
    public async Task<NetLogUploadResult> UploadNetLog(ClientNetLogDumpDto? dump, string? netQuality = null)
    {
        if (dump is null)
        {
            return new NetLogUploadResult(false, "Empty dump.", null, null, null, null);
        }

        string? characterName = null;
        if (_tickEngine.TryGetCharacterState(Context.ConnectionId, out var character) && character is not null)
        {
            characterName = character.Name;
        }

        var http = Context.GetHttpContext();
        var userAgent = http?.Request.Headers.UserAgent.ToString();

        var saved = await _clientNetLogStore.SaveAsync(
                dump,
                Context.ConnectionId,
                characterName,
                userAgent,
                netQuality,
                Context.ConnectionAborted)
            .ConfigureAwait(false);

        return new NetLogUploadResult(
            true,
            $"Saved {saved.FileName}",
            saved.FileName,
            saved.RelativePath,
            saved.FullPath,
            saved.FetchUrl);
    }

    /// <summary>
    /// Receives directional movement input from keyboard (WASD/Arrows) or mobile touch joystick.
    /// Optional facing lets keyboard tank-controls rotate in place (A/D) without strafing.
    /// Sanitized and clamped on the server inside <see cref="TickEngine"/>.
    /// </summary>
    public void SendInput(float moveX, float moveY, float facingX = 0f, float facingY = 0f, bool hasFacing = false)
    {
        _tickEngine.SetPlayerInput(
            Context.ConnectionId,
            new MovementInput(moveX, moveY, facingX, facingY, hasFacing));
    }

    /// <summary>
    /// Switches the player's active Sacred Arts core mode ("None", "Cycle", or "Focus").
    /// </summary>
    public void SetCoreAction(string action)
    {
        var parsed = Enum.TryParse<CoreAction>(action, ignoreCase: true, out var result)
            ? result
            : CoreAction.None;
        _tickEngine.SetCoreAction(Context.ConnectionId, parsed);
    }

    /// <summary>
    /// Receives held manual circulatory controls from the Character Paper Doll window
    /// (Pressure, optional FlowDirection override, Expand/Contract).
    /// </summary>
    public void SendCyclingControl(bool pressure, int flowDirection, int radialDir)
    {
        _tickEngine.SetCyclingControl(Context.ConnectionId, new CyclingControlInput(pressure, flowDirection, radialDir));
    }

    /// <summary>
    /// Toggles the persistent circulatory rotation direction between Clockwise (+1) and Counter-Clockwise (-1).
    /// </summary>
    public CyclingFlowSnapshot? ToggleCyclingDirection() =>
        _tickEngine.ToggleCyclingDirection(Context.ConnectionId);

    /// <summary>
    /// Triggers a rhythmic Breath pulse in the Character Paper Doll circulatory system.
    /// </summary>
    public CyclingFlowSnapshot? TriggerBreathPulse() =>
        _tickEngine.TriggerBreathPulse(Context.ConnectionId);

    /// <summary>
    /// Resets held manual circulatory controls when closing the Character Window.
    /// </summary>
    public void StopManualCycling()
    {
        _tickEngine.StopManualCycling(Context.ConnectionId);
    }

    /// <summary>
    /// Switches the Character Paper Doll between Cycling mode (false) and Techniques crafting/weaving mode (true).
    /// </summary>
    public async Task SetPaperDollMode(bool techniqueMode)
    {
        _tickEngine.SetPaperDollMode(Context.ConnectionId, techniqueMode);
        var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
        if (snap is not null)
        {
            await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Analyzes and loads a player-drawn Paper Doll path into the server TechniqueWeaver.
    /// </summary>
    public async Task<TechniquePathAnalysis?> SetTechniquePath(List<PathPoint> points, string? customName = null)
    {
        var analysis = _tickEngine.SetTechniquePath(Context.ConnectionId, points ?? [], customName);
        var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
        if (snap is not null)
        {
            await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
        }

        return analysis;
    }

    /// <summary>
    /// Clears the current drawn technique path on the Paper Doll.
    /// </summary>
    public async Task ClearTechniquePath()
    {
        _tickEngine.ClearTechniquePath(Context.ConnectionId);
        var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
        if (snap is not null)
        {
            await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Returns starter Sacred Arts technique blueprints personalized to this player's PersonalPathSignature.
    /// </summary>
    public IReadOnlyList<TechniqueBlueprint> GetTechniqueBlueprints() =>
        _tickEngine.GetPersonalizedBlueprints(Context.ConnectionId);

    /// <summary>
    /// Unbinds/deletes a saved technique from this character and flushes to SQL.
    /// </summary>
    public async Task<CoreOperationResult> DeleteTechnique(Guid techniqueId)
    {
        if (!_tickEngine.TryDeleteTechnique(Context.ConnectionId, techniqueId, out var updated, out var message) ||
            updated is null)
        {
            return new CoreOperationResult(false, message);
        }

        _playerRepository.MarkStateUpdated(updated);
        await _playerRepository.FlushCharacterAsync(updated.Id).ConfigureAwait(false);

        var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
        if (snap is not null)
        {
            await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
        }

        return new CoreOperationResult(true, message);
    }

    /// <summary>
    /// Casts a bound Striker, Enforcer, Forger, or Ruler technique live in the world!
    /// </summary>
    public async Task<CoreOperationResult> CastTechnique(Guid techniqueId)
    {
        var success = _tickEngine.TryCastTechnique(Context.ConnectionId, techniqueId, out var message);
        if (success)
        {
            var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
            if (snap is not null)
            {
                await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
            }
        }

        return new CoreOperationResult(success, message);
    }

    /// <summary>
    /// Fires the character's placeholder default Striker technique forward in their facing direction.
    /// </summary>
    public StrikerCastResult CastStriker()
    {
        var success = _tickEngine.TryCastStriker(Context.ConnectionId, out var effect, out var message);
        return new StrikerCastResult(success, message, effect);
    }

    /// <summary>
    /// Switches which split core is currently active (incurs adjustable rapid-switch strain if swapped rapidly).
    /// </summary>
    public async Task<CoreOperationResult> SelectCore(Guid coreId)
    {
        var success = _tickEngine.TrySelectCore(Context.ConnectionId, coreId, out var message);
        if (success)
        {
            var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
            if (snap is not null)
            {
                await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
            }
        }

        return new CoreOperationResult(success, message);
    }

    /// <summary>
    /// Changes the active core's cycling technique (and optional target aspect for Refining Filter).
    /// </summary>
    public async Task<CoreOperationResult> SetCyclingTechnique(string techniqueId, string? targetPurifyAspect = null)
    {
        var success = _tickEngine.TrySetCyclingTechnique(
            Context.ConnectionId,
            techniqueId,
            targetPurifyAspect,
            out var message);
        if (success)
        {
            var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
            if (snap is not null)
            {
                await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
            }
        }

        return new CoreOperationResult(success, message);
    }

    /// <summary>
    /// Sets or clears the active core's desired target aspect ratio (makes cycling faster toward the goal
    /// and harder to drift away from it).
    /// </summary>
    public async Task<CoreOperationResult> SetCoreTargetRatio(Dictionary<string, float>? targetMix)
    {
        var success = _tickEngine.TrySetCoreTargetRatio(Context.ConnectionId, targetMix, out var message);
        if (success)
        {
            var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
            if (snap is not null)
            {
                await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
            }
        }

        return new CoreOperationResult(success, message);
    }

    /// <summary>
    /// Splits the active core (Foundation/Copper only, 40%/40% MadraMax with 20% lost, full CoreDensity preserved)
    /// and immediately flushes the newly created <see cref="PlayerCore"/> row to SQL.
    /// </summary>
    public async Task<CoreOperationResult> SplitCore()
    {
        if (!_tickEngine.TrySplitActiveCore(Context.ConnectionId, out var updated, out var message) ||
            updated is null)
        {
            return new CoreOperationResult(false, message);
        }

        _playerRepository.MarkStateUpdated(updated);
        await _playerRepository.FlushCharacterAsync(updated.Id).ConfigureAwait(false);

        var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
        if (snap is not null)
        {
            await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
        }

        _logger.LogInformation(
            "Character {CharacterName} ({CharacterId}) split core; now owns {CoreCount} cores.",
            updated.Name,
            updated.Id,
            updated.Cores.Count);

        return new CoreOperationResult(true, message, updated);
    }

    /// <summary>
    /// Returns the caller's full multi-container inventory (Hands, Pockets, Backpack, Soulspace,
    /// plus nearby Chests, Carts, and Pack Animals) with live availability &amp; privacy metadata.
    /// </summary>
    public CharacterInventorySnapshot? GetInventory() =>
        _tickEngine.GetCharacterInventory(Context.ConnectionId);

    /// <summary>
    /// Returns the caller's visible Wurm-style trade skill tree (levels, progress, effect multipliers).
    /// </summary>
    public SkillTreeSnapshot? GetSkillTree() =>
        _tickEngine.GetSkillTree(Context.ConnectionId);

    /// <summary>
    /// Returns the caller's soft-gated mundane craft book (combine/process).
    /// </summary>
    public CraftBookSnapshot? GetCraftBook() =>
        _tickEngine.GetCraftBook(Context.ConnectionId);

    /// <summary>
    /// Starts a mundane craft recipe (timed cast → spend/deposit via inventory access).
    /// </summary>
    public InventoryActionResult CraftRecipe(string recipeId)
    {
        _ = _tickEngine.TryCraftRecipe(Context.ConnectionId, recipeId, out var result);
        return result;
    }

    /// <summary>Flat Runes book (known glyphs for the no-paper-doll draw page).</summary>
    public RuneBookSnapshot GetRuneBook() =>
        _tickEngine.BuildRuneBook(Context.ConnectionId);

    /// <summary>Practice-draw a rune path; high resonance discovers the glyph and craft recipe.</summary>
    public object PracticeRune(string runeId, IReadOnlyList<PathPoint> pathPoints)
    {
        var ok = _tickEngine.TryPracticeRune(
            Context.ConnectionId,
            runeId,
            pathPoints ?? Array.Empty<PathPoint>(),
            out var message,
            out var score,
            out var discovered);
        return new { success = ok, message, score, discovered };
    }

    /// <summary>
    /// Transfers items between two accessible containers (enforcing bulk, weight, slot, availability,
    /// and Soulspace privacy rules) and persists modified containers immediately to SQL.
    /// </summary>
    public async Task<InventoryActionResult> TransferInventoryItem(
        Guid sourceContainerId,
        Guid itemId,
        Guid destContainerId,
        int quantity)
    {
        var ok = _tickEngine.TryTransferItem(
            Context.ConnectionId,
            sourceContainerId,
            itemId,
            destContainerId,
            quantity,
            out var result,
            out var modified);

        if (ok && modified.Count > 0)
        {
            await _inventoryRepository.SaveContainersAsync(modified).ConfigureAwait(false);
            var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
            if (snap is not null)
            {
                await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
            }
        }

        return result;
    }

    /// <summary>
    /// Consumes 1 unit of a consumable item (Orus Fruit, Healing Salve, Spirit Water Flask) from an available container.
    /// </summary>
    public async Task<InventoryActionResult> UseInventoryItem(Guid containerId, Guid itemId)
    {
        var ok = _tickEngine.TryUseItem(
            Context.ConnectionId,
            containerId,
            itemId,
            out var result,
            out var modified);

        if (ok)
        {
            if (modified is not null)
            {
                await _inventoryRepository.UpsertContainerAsync(modified).ConfigureAwait(false);
            }

            // Always push a snapshot on success so timed actions (e.g. Repair cast start) update the HUD bar.
            var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
            if (snap is not null)
            {
                await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
            }
        }

        return result;
    }

    /// <summary>
    /// Equips an item into its Paper Doll slot, swapping out whatever occupied that slot.
    /// </summary>
    public async Task<InventoryActionResult> EquipItem(Guid sourceContainerId, Guid itemId)
    {
        var ok = _tickEngine.TryEquipItem(
            Context.ConnectionId,
            sourceContainerId,
            itemId,
            out var result,
            out var modified);

        if (ok)
        {
            await SaveContainersAndPushSnapshotAsync(modified).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>
    /// Unequips an item from its Paper Doll slot into <paramref name="preferredDestContainerId"/> or the
    /// first personal container with room.
    /// </summary>
    public async Task<InventoryActionResult> UnequipItem(Guid itemId, Guid? preferredDestContainerId)
    {
        var ok = _tickEngine.TryUnequipItem(
            Context.ConnectionId,
            itemId,
            preferredDestContainerId,
            out var result,
            out var modified);

        if (ok)
        {
            await SaveContainersAndPushSnapshotAsync(modified).ConfigureAwait(false);
        }

        return result;
    }

    private async Task SaveContainersAndPushSnapshotAsync(IReadOnlyList<InventoryContainer> modified)
    {
        if (modified.Count > 0)
        {
            await _inventoryRepository.SaveContainersAsync(modified).ConfigureAwait(false);
        }

        var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
        if (snap is not null)
        {
            await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Performs an equipped weapon/tool action (Attack, Dig, Flatten, Raise, Mine) from the ability hotbar.
    /// Terrain-sculpting tools persist heightmap changes to SQL immediately.
    /// </summary>
    public async Task<InventoryActionResult> UseItemAction(Guid containerId, Guid itemId, string actionId)
    {
        var ok = _tickEngine.TryUseItemAction(
            Context.ConnectionId,
            containerId,
            itemId,
            actionId,
            out var result,
            out var terrainUpserted,
            out var terrainRemoved);

        if (ok)
        {
            if (terrainUpserted.Count > 0)
            {
                await _worldTileRepository.UpsertTerrainVerticesAsync(terrainUpserted).ConfigureAwait(false);
            }

            if (terrainRemoved.Count > 0)
            {
                var zoneId = _tickEngine.TryGetCharacterState(Context.ConnectionId, out var ch) && ch is not null
                    ? ch.ZoneId
                    : "StartingValley_Center";
                await _worldTileRepository.DeleteTerrainVerticesAsync(zoneId, terrainRemoved).ConfigureAwait(false);
            }

            var dirtyContainers = _tickEngine.DrainDirtyContainers();
            if (dirtyContainers.Count > 0)
            {
                await _inventoryRepository.SaveContainersAsync(dirtyContainers).ConfigureAwait(false);
            }

            foreach (var deletedId in _tickEngine.DrainDeletedContainerIds())
            {
                await _inventoryRepository.DeleteContainerAsync(deletedId).ConfigureAwait(false);
            }

            var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
            if (snap is not null)
            {
                await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
            }
        }

        return result;
    }

    /// <summary>
    /// Equips or sets down a wearable container (e.g. Backpack), toggling its live availability.
    /// </summary>
    public async Task<InventoryActionResult> ToggleContainerEquip(Guid containerId)
    {
        var ok = _tickEngine.TryToggleContainerEquip(
            Context.ConnectionId,
            containerId,
            out var result,
            out var modified);

        if (ok && modified is not null)
        {
            await _inventoryRepository.UpsertContainerAsync(modified).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>
    /// Hitches (Follow Me) or Parks a nearby Cart or Pack Animal in the 3D world.
    /// </summary>
    public async Task<InventoryActionResult> ToggleContainerFollow(Guid containerId)
    {
        var ok = _tickEngine.TryToggleContainerFollow(
            Context.ConnectionId,
            containerId,
            out var result,
            out var modified);

        if (ok && modified is not null)
        {
            await _inventoryRepository.UpsertContainerAsync(modified).ConfigureAwait(false);
            var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
            if (snap is not null)
            {
                await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
            }
        }

        return result;
    }

    /// <summary>
    /// Drops or places an item from an accessible container onto the 3D world in front of the player,
    /// persisting it to SQL and activating dynamic Vital Aura if the item radiates an aspect.
    /// </summary>
    public async Task<InventoryActionResult> DropInventoryItem(
        Guid sourceContainerId,
        Guid itemId,
        int quantity)
    {
        var ok = _tickEngine.TryDropItem(
            Context.ConnectionId,
            sourceContainerId,
            itemId,
            quantity,
            out var result,
            out var modifiedSource,
            out var createdGround);

        if (ok)
        {
            var toSave = new List<InventoryContainer>(2);
            if (modifiedSource is not null) toSave.Add(modifiedSource);
            if (createdGround is not null) toSave.Add(createdGround);
            if (toSave.Count > 0)
            {
                await _inventoryRepository.SaveContainersAsync(toSave).ConfigureAwait(false);
            }

            var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
            if (snap is not null)
            {
                await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
            }
        }

        return result;
    }

    /// <summary>
    /// Picks up a placed/dropped ground item within reach into an optional destination container
    /// (or the best-fitting personal container), deleting the ground prop from SQL and removing its aura.
    /// </summary>
    public async Task<InventoryActionResult> PickupWorldItem(
        Guid groundContainerId,
        Guid? preferredDestContainerId = null)
    {
        var ok = _tickEngine.TryPickupGroundItem(
            Context.ConnectionId,
            groundContainerId,
            preferredDestContainerId,
            out var result,
            out var modifiedDest,
            out var deletedGround);

        if (ok)
        {
            if (modifiedDest is not null)
            {
                await _inventoryRepository.UpsertContainerAsync(modifiedDest).ConfigureAwait(false);
            }
            if (deletedGround)
            {
                await _inventoryRepository.DeleteContainerAsync(groundContainerId).ConfigureAwait(false);
            }

            var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
            if (snap is not null)
            {
                await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
            }
        }

        return result;
    }

    /// <summary>
    /// Spends one matching material from the caller's bags to mend a damaged structure in reach.
    /// Trees, rocks, and bushes are harvested by breaking them, not repaired.
    /// </summary>
    public async Task<InventoryActionResult> RepairStructure(int tileX, int tileY, float z)
    {
        var ok = _tickEngine.TryRepairStructure(
            Context.ConnectionId,
            tileX,
            tileY,
            z,
            out var result,
            out var modified,
            out var repairedTile);

        if (ok)
        {
            if (modified is not null)
            {
                await _inventoryRepository.UpsertContainerAsync(modified).ConfigureAwait(false);
            }

            if (repairedTile is not null)
            {
                await _worldTileRepository.UpsertAsync(repairedTile).ConfigureAwait(false);
            }

            var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
            if (snap is not null)
            {
                await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
            }
        }

        return result;
    }

    /// <summary>
    /// Player hammer build: spends Rough Stone / Cut Wood in reach and places a stone/wood structure.
    /// </summary>
    public async Task<InventoryActionResult> BuildWorldTile(int tileX, int tileY, float z, string tileType)
    {
        var ok = _tickEngine.TryPlayerBuildTile(
            Context.ConnectionId,
            tileX,
            tileY,
            z,
            tileType,
            out var result,
            out var placed,
            out var modified);

        if (ok)
        {
            if (modified.Count > 0)
            {
                await _inventoryRepository.SaveContainersAsync(modified).ConfigureAwait(false);
            }

            foreach (var deletedId in _tickEngine.DrainDeletedContainerIds())
            {
                await _inventoryRepository.DeleteContainerAsync(deletedId).ConfigureAwait(false);
            }

            if (placed is not null)
            {
                await _worldTileRepository.UpsertAsync(placed).ConfigureAwait(false);
            }

            var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
            if (snap is not null)
            {
                await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
            }
        }

        return result;
    }

    /// <summary>
    /// Admin-only live in-world map builder: places, updates, or erases (when <c>Empty</c>) a 3D tile
    /// at (tileX, tileY, z) in the caller's active zone and persists it immediately to SQL.
    /// </summary>
    public async Task<CoreOperationResult> SetWorldTile(int tileX, int tileY, float z, string tileType)
    {
        if (!_tickEngine.TryGetCharacterState(Context.ConnectionId, out var ch) || ch is null)
        {
            return new CoreOperationResult(false, "No active character session.");
        }

        var account = await _accountRepository.GetByIdAsync(ch.AccountId).ConfigureAwait(false);
        if (account is null || !account.IsAdmin)
        {
            return new CoreOperationResult(false, "Admin permissions required to edit world geometry.");
        }

        if (!WorldTileTypes.IsValid(tileType))
        {
            return new CoreOperationResult(false, $"Unknown tile type '{tileType}'.");
        }

        var snappedZ = WorldTileTypes.SnapZ(z);
        var normalizedType = WorldTileTypes.Normalize(tileType);
        var saved = _tickEngine.SetWorldTile(ch.ZoneId, tileX, tileY, snappedZ, normalizedType);

        if (saved is null)
        {
            await _worldTileRepository.DeleteAsync(ch.ZoneId, tileX, tileY, snappedZ).ConfigureAwait(false);
        }
        else
        {
            await _worldTileRepository.UpsertAsync(saved).ConfigureAwait(false);
        }

        var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
        if (snap is not null)
        {
            await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
        }

        var actionText = saved is null
            ? $"Erased tile at ({tileX}, {tileY}, Z={snappedZ:0.##})."
            : $"Placed {normalizedType} at ({tileX}, {tileY}, Z={snappedZ:0.##}).";
        return new CoreOperationResult(true, actionText);
    }

    /// <summary>
    /// Admin-only live terrain sculpting brush (Raise, Lower, Flatten, or Reset) around integer vertex (vertexX, vertexY).
    /// Persists custom sculpted hills and flattened pads immediately to SQL (<c>TerrainVertices</c>).
    /// </summary>
    public async Task<CoreOperationResult> SculptTerrain(int vertexX, int vertexY, string mode, float targetZ)
    {
        if (!_tickEngine.TryGetCharacterState(Context.ConnectionId, out var ch) || ch is null)
        {
            return new CoreOperationResult(false, "No active character session.");
        }

        var account = await _accountRepository.GetByIdAsync(ch.AccountId).ConfigureAwait(false);
        if (account is null || !account.IsAdmin)
        {
            return new CoreOperationResult(false, "Admin permissions required to sculpt terrain.");
        }

        if (!TerrainSculptModes.IsValid(mode))
        {
            return new CoreOperationResult(false, $"Unknown terrain brush mode '{mode}'.");
        }

        var normalizedMode = TerrainSculptModes.Normalize(mode);
        var (upserted, removed) = _tickEngine.SculptTerrain(ch.ZoneId, vertexX, vertexY, normalizedMode, targetZ);

        if (upserted.Count > 0)
        {
            await _worldTileRepository.UpsertTerrainVerticesAsync(upserted).ConfigureAwait(false);
        }

        if (removed.Count > 0)
        {
            await _worldTileRepository.DeleteTerrainVerticesAsync(ch.ZoneId, removed).ConfigureAwait(false);
        }

        var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
        if (snap is not null)
        {
            await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
        }

        return new CoreOperationResult(
            true,
            $"Terrain {normalizedMode} applied at ({vertexX}, {vertexY}).");
    }

    /// <summary>
    /// Advances a Foundation character with 100% CoreDensity to Copper stage, unlocking Copper Sight.
    /// </summary>
    public async Task<BreakthroughResult> TriggerBreakthrough()
    {
        if (!_tickEngine.TryBreakthrough(Context.ConnectionId, out var updated, out var message) ||
            updated is null)
        {
            return new BreakthroughResult(false, message, null);
        }

        _playerRepository.MarkStateUpdated(updated);
        await _playerRepository.FlushCharacterAsync(updated.Id).ConfigureAwait(false);
        await _accountRepository.UpdateHighestStageIfHigherAsync(updated.AccountId, updated.Stage).ConfigureAwait(false);

        var freshSnapshot = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
        if (freshSnapshot is not null)
        {
            await Clients.Caller.SendAsync(WorldStateEvent, freshSnapshot).ConfigureAwait(false);
        }

        _logger.LogInformation(
            "Character {CharacterName} ({CharacterId}) advanced to {Stage}.",
            updated.Name,
            updated.Id,
            updated.Stage);

        return new BreakthroughResult(true, message, updated);
    }

    /// <summary>
    /// Travels to a connected Sacred Valley zone (clan/school/border). Spawns at local (0,0).
    /// </summary>
    public async Task<TravelZoneResult> TravelToZone(string zoneId)
    {
        if (!_tickEngine.TryTravelToZone(Context.ConnectionId, zoneId, out var message, requireConnection: true) ||
            !_tickEngine.TryGetCharacterState(Context.ConnectionId, out var updated) ||
            updated is null)
        {
            return new TravelZoneResult(false, message, null);
        }

        _playerRepository.MarkStateUpdated(updated);
        await _playerRepository.FlushCharacterAsync(updated.Id).ConfigureAwait(false);

        var freshSnapshot = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
        if (freshSnapshot is not null)
        {
            await Clients.Caller.SendAsync(WorldStateEvent, freshSnapshot).ConfigureAwait(false);
        }

        return new TravelZoneResult(true, message, updated);
    }

    /// <summary>Talk to a nearby NPC (dialogue, offered quests, shop preview, teach offers).</summary>
    public Task<NpcInteractResult> TalkToNpc(Guid npcId) =>
        Task.FromResult(_tickEngine.TalkToNpc(Context.ConnectionId, npcId));

    /// <summary>Learn a recipe / technique / cycling method / Path from a teacher NPC.</summary>
    public async Task<NpcInteractResult> LearnFromNpc(Guid npcId, string teachKind, string teachId)
    {
        var result = _tickEngine.LearnFromNpc(Context.ConnectionId, npcId, teachKind, teachId);
        if (result.Success &&
            _tickEngine.TryGetCharacterState(Context.ConnectionId, out var updated) &&
            updated is not null)
        {
            _playerRepository.MarkStateUpdated(updated);
            await _playerRepository.FlushCharacterAsync(updated.Id).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>Accept a visible quest from an NPC.</summary>
    public async Task<NpcInteractResult> AcceptNpcQuest(Guid npcId, string questId)
    {
        var result = _tickEngine.AcceptNpcQuest(Context.ConnectionId, npcId, questId);
        if (result.Success)
        {
            await PersistNpcSideEffectsAsync().ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>Turn in a quest (kill or deliver). Invisible quests may complete here without prior UI listing.</summary>
    public async Task<NpcInteractResult> TurnInNpcQuest(Guid npcId, string questId)
    {
        var result = _tickEngine.TurnInNpcQuest(Context.ConnectionId, npcId, questId);
        if (result.Success)
        {
            await PersistNpcSideEffectsAsync().ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>Silent gift for invisible deliver quests (anti-wiki discovery path).</summary>
    public async Task<NpcInteractResult> OfferGiftToNpc(Guid npcId, string itemDefinitionId, int quantity)
    {
        var result = _tickEngine.OfferGiftToNpc(Context.ConnectionId, npcId, itemDefinitionId, quantity);
        if (result.Success)
        {
            await PersistNpcSideEffectsAsync().ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>Buy from a shop NPC for Lowgrade Scales.</summary>
    public async Task<InventoryActionResult> ShopBuy(Guid npcId, string itemDefinitionId, int quantity)
    {
        var result = _tickEngine.ShopBuy(Context.ConnectionId, npcId, itemDefinitionId, quantity);
        if (result.Success)
        {
            await PersistNpcSideEffectsAsync().ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>Sell to a shop NPC for Lowgrade Scales.</summary>
    public async Task<InventoryActionResult> ShopSell(Guid npcId, string itemDefinitionId, int quantity)
    {
        var result = _tickEngine.ShopSell(Context.ConnectionId, npcId, itemDefinitionId, quantity);
        if (result.Success)
        {
            await PersistNpcSideEffectsAsync().ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>Visible quest log only (invisible quests omitted until discovered/completed).</summary>
    public Task<IReadOnlyList<QuestLogEntrySnapshot>> GetQuestLog() =>
        Task.FromResult(_tickEngine.GetQuestLog(Context.ConnectionId));

    private async Task PersistNpcSideEffectsAsync()
    {
        if (_tickEngine.TryGetCharacterState(Context.ConnectionId, out var character) && character is not null)
        {
            _playerRepository.MarkStateUpdated(character);
        }

        var dirtyContainers = _tickEngine.DrainDirtyContainers();
        if (dirtyContainers.Count > 0)
        {
            await _inventoryRepository.SaveContainersAsync(dirtyContainers).ConfigureAwait(false);
        }

        foreach (var deletedId in _tickEngine.DrainDeletedContainerIds())
        {
            await _inventoryRepository.DeleteContainerAsync(deletedId).ConfigureAwait(false);
        }

        var snap = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
        if (snap is not null)
        {
            await Clients.Caller.SendAsync(WorldStateEvent, snap).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Detaches the active character from <see cref="TickEngine"/> and flushes its final position to SQL.
    /// </summary>
    public async Task LeaveWorld()
    {
        if (!_tickEngine.LeaveWorld(Context.ConnectionId, out var session, out var latestCharacter) ||
            session is null)
        {
            return;
        }

        await PersistAndFlushAsync(session.CharacterId, latestCharacter, "LeaveWorld").ConfigureAwait(false);
        await BroadcastStatusAsync().ConfigureAwait(false);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (_tickEngine.LeaveWorld(Context.ConnectionId, out var session, out var latestCharacter) &&
            session is not null)
        {
            _logger.LogInformation(
                "Connection {ConnectionId} disconnected; flushing state for {CharacterName} ({CharacterId}).",
                Context.ConnectionId,
                session.CharacterName,
                session.CharacterId);

            await PersistAndFlushAsync(session.CharacterId, latestCharacter, "Disconnect").ConfigureAwait(false);
            await BroadcastStatusAsync().ConfigureAwait(false);
        }

        await base.OnDisconnectedAsync(exception).ConfigureAwait(false);
    }

    private async Task PersistAndFlushAsync(
        Guid characterId,
        PlayerCharacter? latestCharacter,
        string reason)
    {
        var character = latestCharacter ?? await _playerRepository.GetByIdAsync(characterId).ConfigureAwait(false);
        if (character is not null)
        {
            character.LastSeenAt = DateTime.UtcNow;
            _playerRepository.MarkStateUpdated(character);
        }

        await _playerRepository.FlushCharacterAsync(characterId).ConfigureAwait(false);
        _logger.LogDebug("Completed {Reason} flush for character {CharacterId}.", reason, characterId);
    }

    private Task BroadcastStatusAsync() =>
        Clients.All.SendAsync(ServerStatusEvent, _gameLoop.BuildCurrentSnapshot());
}
