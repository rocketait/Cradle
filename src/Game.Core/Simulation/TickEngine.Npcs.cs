using Game.Core.Models;
using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// NPC duties, quests (including anti-wiki invisible), citizen-home guards, and shop trading.
/// </summary>
public sealed partial class TickEngine
{
    public const float NpcInteractReach = 3.2f;
    public const float NpcRespawnSeconds = 45f;
    private const float WorldDaySeconds = 1200f; // 20 min real ≈ 1 in-game day for readable schedules

    private readonly Dictionary<Guid, NpcActor> _npcs = new();
    private readonly Dictionary<Guid, float> _vandalismByCharacter = new();
    private readonly Dictionary<(Guid NpcId, Guid CharacterId), int> _beastKindness = new();
    private readonly Dictionary<string, Dictionary<string, int>> _shopStock = new(StringComparer.OrdinalIgnoreCase);
    private readonly NpcAdminCatalog _npcAdmin = NpcAdminCatalog.CreateDefault();
    private readonly Random _npcLootRng = new(44021);
    private float _worldTimeOfDayHours = 9f; // start mid-morning

    private void InitializeStarterNpcsLocked()
    {
        if (_npcs.Count > 0)
        {
            return;
        }

        foreach (var def in NpcCatalog.BuildStarterValleyNpcs())
        {
            var actor = NpcCatalog.CreateActor(def);
            EnsureNightHomeSleepLocked(actor);
            ApplyZoneDangerToNpcLocked(actor);
            _npcAdmin.ApplyToActor(actor);
            _npcs[def.Id] = actor;
        }

        foreach (var def in SacredValleyNpcCatalog.BuildAll())
        {
            var actor = NpcCatalog.CreateActor(def);
            // Teachers/villagers sleep at Home; daytime Teach/work posts use schedule waypoints.
            EnsureNightHomeSleepLocked(actor);
            ApplyZoneDangerToNpcLocked(actor);
            _npcAdmin.ApplyToActor(actor);
            _npcs[def.Id] = actor;
        }

        foreach (var def in SacredBeastCatalog.BuildStarterBeasts())
        {
            var actor = NpcCatalog.CreateActor(def);
            ApplyZoneDangerToNpcLocked(actor);
            _npcAdmin.ApplyToActor(actor);
            _npcs[def.Id] = actor;
        }

        foreach (var def in SacredBeastCatalog.BuildWeiWildlife())
        {
            var actor = NpcCatalog.CreateActor(def);
            ApplyZoneDangerToNpcLocked(actor);
            _npcAdmin.ApplyToActor(actor);
            _npcs[def.Id] = actor;
        }

        foreach (var def in SacredValleyPathNetworkCatalog.BuildTravelers())
        {
            var actor = NpcCatalog.CreateActor(def);
            EnsureNightHomeSleepLocked(actor);
            ApplyZoneDangerToNpcLocked(actor);
            _npcAdmin.ApplyToActor(actor);
            _npcs[def.Id] = actor;
        }

        foreach (var def in SacredBeastCatalog.BuildPathNetworkWildlife())
        {
            var actor = NpcCatalog.CreateActor(def);
            ApplyZoneDangerToNpcLocked(actor);
            _npcAdmin.ApplyToActor(actor);
            _npcs[def.Id] = actor;
        }

        foreach (var actor in _npcs.Values)
        {
            PromoteNpcToGlobalLocked(actor);
        }

        ResyncShopStockFromAdminLocked(resetQuantities: true);
    }

    private void ResyncShopStockFromAdminLocked(bool resetQuantities)
    {
        foreach (var shop in _npcAdmin.GetShops())
        {
            if (!_shopStock.TryGetValue(shop.Id, out var stock) || resetQuantities)
            {
                stock = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                _shopStock[shop.Id] = stock;
            }

            foreach (var line in shop.Stock)
            {
                if (resetQuantities || !stock.ContainsKey(line.ItemDefinitionId))
                {
                    stock[line.ItemDefinitionId] = line.StockQuantity;
                }
            }

            // Drop removed catalog lines from live stock.
            foreach (var key in stock.Keys.ToArray())
            {
                if (!shop.Stock.Any(s =>
                        string.Equals(s.ItemDefinitionId, key, StringComparison.OrdinalIgnoreCase)))
                {
                    stock.Remove(key);
                }
            }
        }
    }

    private void ApplyAdminTuningToAllNpcsLocked()
    {
        foreach (var npc in _npcs.Values)
        {
            _npcAdmin.ApplyToActor(npc);
        }

        RefreshNpcDutiesLocked();
    }

    /// <summary>Test/admin helper: replace the live NPC roster.</summary>
    public void LoadNpcs(IEnumerable<NpcDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        lock (_simLock)
        {
            _npcs.Clear();
            foreach (var def in definitions)
            {
                var actor = NpcCatalog.CreateActor(def);
                _npcAdmin.ApplyToActor(actor);
                PromoteNpcToGlobalLocked(actor);
                _npcs[def.Id] = actor;
            }
        }
    }

    public NpcAdminStateDto GetNpcAdminState()
    {
        lock (_simLock)
        {
            InitializeStarterNpcsLocked();
            return new NpcAdminStateDto(
                Templates: _npcAdmin.GetTemplates(),
                Shops: _npcAdmin.GetShops(),
                GuardAggroThreshold: _npcAdmin.GuardAggroThreshold,
                WorldTimeOfDayHours: MathF.Round(_worldTimeOfDayHours, 2));
        }
    }

    public bool TryUpdateNpcTemplateTuning(
        string templateId,
        NpcTemplateTuningUpdateRequest request,
        out NpcTemplateTuning? updated,
        out string message)
    {
        ArgumentNullException.ThrowIfNull(request);
        lock (_simLock)
        {
            InitializeStarterNpcsLocked();
            if (!_npcAdmin.TryUpdateTemplate(templateId, request, out updated) || updated is null)
            {
                message = "Unknown NPC template.";
                return false;
            }

            ApplyAdminTuningToAllNpcsLocked();
            message = $"Updated {updated.DisplayName}.";
            return true;
        }
    }

    public bool TryUpdateShopStockTuning(
        string shopId,
        ShopStockUpdateRequest request,
        out ShopTuning? updated,
        out string message)
    {
        ArgumentNullException.ThrowIfNull(request);
        lock (_simLock)
        {
            InitializeStarterNpcsLocked();
            if (!_npcAdmin.TryUpdateShopStock(shopId, request, out updated) || updated is null)
            {
                message = "Shop or item not found.";
                return false;
            }

            ResyncShopStockFromAdminLocked(resetQuantities: false);
            // Refresh prices are catalog-side; sync stock caps for edited line.
            if (!request.Remove &&
                _shopStock.TryGetValue(shopId, out var stock) &&
                request.StockQuantity is int qty)
            {
                stock[request.ItemDefinitionId.Trim()] = Math.Max(0, qty);
            }

            message = request.Remove
                ? $"Removed {request.ItemDefinitionId} from {updated.Name}."
                : $"Updated {request.ItemDefinitionId} in {updated.Name}.";
            return true;
        }
    }

    public bool TrySetGuardAggroThreshold(float threshold, out string message)
    {
        lock (_simLock)
        {
            _npcAdmin.GuardAggroThreshold = threshold;
            message = $"Guard aggro threshold set to {_npcAdmin.GuardAggroThreshold:0.#}.";
            return true;
        }
    }

    public bool TryResetNpcAdminDefaults(out string message)
    {
        lock (_simLock)
        {
            _npcAdmin.ResetToDefaults();
            ApplyAdminTuningToAllNpcsLocked();
            ResyncShopStockFromAdminLocked(resetQuantities: true);
            message = "NPC admin catalogs reset to valley defaults.";
            return true;
        }
    }

    public IReadOnlyList<WorldNpcSnapshot> GetNpcSnapshots()
    {
        lock (_simLock)
        {
            return _npcs.Values.Select(n => n.ToSnapshot()).ToArray();
        }
    }

    public float GetWorldTimeOfDayHours()
    {
        lock (_simLock)
        {
            return _worldTimeOfDayHours;
        }
    }

    public void SetWorldTimeOfDayHours(float hours)
    {
        lock (_simLock)
        {
            var h = hours % 24f;
            if (h < 0f)
            {
                h += 24f;
            }

            _worldTimeOfDayHours = h;
            RefreshNpcDutiesLocked();
        }
    }

    private void StepNpcsLocked(float dt)
    {
        InitializeStarterNpcsLocked();

        _worldTimeOfDayHours = (_worldTimeOfDayHours + (dt / WorldDaySeconds) * 24f) % 24f;
        if (_worldTimeOfDayHours < 0f)
        {
            _worldTimeOfDayHours += 24f;
        }

        // Decay vandalism scores.
        if (_vandalismByCharacter.Count > 0)
        {
            foreach (var id in _vandalismByCharacter.Keys.ToArray())
            {
                var next = GuardRules.DecayScore(_vandalismByCharacter[id], dt);
                if (next <= 0.05f)
                {
                    _vandalismByCharacter.Remove(id);
                }
                else
                {
                    _vandalismByCharacter[id] = next;
                }
            }
        }

        RefreshNpcDutiesLocked();

        foreach (var npc in _npcs.Values)
        {
            if (npc.RespawnSecondsRemaining > 0f)
            {
                npc.RespawnSecondsRemaining = MathF.Max(0f, npc.RespawnSecondsRemaining - dt);
                if (npc.RespawnSecondsRemaining <= 0f)
                {
                    npc.Health = npc.MaxHealth;
                    npc.X = npc.HomeX;
                    npc.Y = npc.HomeY;
                    npc.Z = npc.HomeZ;
                    npc.AggroCharacterId = null;
                }

                continue;
            }

            if (npc.AttackCooldownRemaining > 0f)
            {
                npc.AttackCooldownRemaining = MathF.Max(0f, npc.AttackCooldownRemaining - dt);
            }

            if (npc.AggroCharacterId is Guid aggroId)
            {
                StepCombatAggroLocked(npc, aggroId, dt);
                SnapOutdoorNpcToTerrainLocked(npc);
                continue;
            }

            if (npc.IsHostile ||
                string.Equals(npc.AiBehavior, NpcAiBehaviors.Aggressive, StringComparison.OrdinalIgnoreCase))
            {
                StepHostileAiLocked(npc, dt);
                SnapOutdoorNpcToTerrainLocked(npc);
                continue;
            }

            // All duties (including Sleep/Eat) walk to their waypoint; once arrived, StepTowardTarget no-ops.
            NpcDutyRules.StepTowardTarget(npc, dt);
            SnapOutdoorNpcToTerrainLocked(npc);
        }
    }


    private void PromoteNpcToGlobalLocked(NpcActor npc)
    {
        if (!_chunkWorld.TryGetPlacement(npc.ZoneId, out var placement))
        {
            return;
        }

        if (placement.ContainsLocal(npc.X, npc.Y))
        {
            npc.X = placement.ToGlobalX(npc.X);
            npc.Y = placement.ToGlobalY(npc.Y);
        }

        if (placement.ContainsLocal(npc.HomeX, npc.HomeY))
        {
            npc.HomeX = placement.ToGlobalX(npc.HomeX);
            npc.HomeY = placement.ToGlobalY(npc.HomeY);
        }

        if (placement.ContainsLocal(npc.TargetX, npc.TargetY))
        {
            npc.TargetX = placement.ToGlobalX(npc.TargetX);
            npc.TargetY = placement.ToGlobalY(npc.TargetY);
        }

        if (npc.Schedule.Count > 0)
        {
            var next = new List<NpcScheduleEntry>(npc.Schedule.Count);
            foreach (var entry in npc.Schedule)
            {
                var wx = entry.WaypointX;
                var wy = entry.WaypointY;
                if (placement.ContainsLocal(wx, wy))
                {
                    wx = placement.ToGlobalX(wx);
                    wy = placement.ToGlobalY(wy);
                }

                next.Add(entry with { WaypointX = wx, WaypointY = wy });
            }

            npc.Schedule = next;
        }

        SnapOutdoorNpcToTerrainLocked(npc);
    }

    /// <summary>
    /// Keep outdoor NPCs flush with the heightfield so HomeZ=0 seeds do not float on rolling hills.
    /// Subterranean posts (well below terrain) keep their authored Z.
    /// </summary>
    private void SnapOutdoorNpcToTerrainLocked(NpcActor npc)
    {
        var terrainZ = _worldMap.GetTerrainHeightGlobal(npc.X, npc.Y);
        if (npc.TargetZ < terrainZ - 0.75f)
        {
            return;
        }

        npc.Z = terrainZ;
        if (npc.TargetZ >= terrainZ - 0.5f)
        {
            npc.TargetZ = terrainZ;
        }
    }

    /// <summary>
    /// Hostile NPCs grow tougher farther from clan hearts (borders / school peaks).
    /// </summary>
    private static void ApplyZoneDangerToNpcLocked(NpcActor actor)
    {
        if (!actor.IsHostile)
        {
            return;
        }

        var danger = SacredValleyZoneCatalog.GetDangerMultiplier(actor.ZoneId);
        if (MathF.Abs(danger - 1f) < 0.01f)
        {
            return;
        }

        actor.MaxHealth = MathF.Max(1f, actor.MaxHealth * danger);
        actor.Health = actor.MaxHealth;
        actor.KillXp = MathF.Max(0f, actor.KillXp * danger);
    }

    /// <summary>
    /// Civilians without a Sleep window get a night home window so they return to <see cref="NpcActor.HomeX"/> /
    /// <see cref="NpcActor.HomeY"/>. Guards keep night patrol; vermin/hostiles stay prowling.
    /// </summary>
    private static void EnsureNightHomeSleepLocked(NpcActor actor)
    {
        if (actor.IsHostile ||
            string.Equals(actor.Role, NpcRoles.Vermin, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(actor.Role, NpcRoles.SacredBeast, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(actor.Role, NpcRoles.Guard, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (actor.Schedule.Any(e =>
                string.Equals(e.DutyKind, NpcDutyKinds.Sleep, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        actor.Schedule = actor.Schedule
            .Append(new NpcScheduleEntry(20f, 7f, NpcDutyKinds.Sleep, actor.HomeX, actor.HomeY, actor.HomeZ))
            .ToArray();
    }

    private void RefreshNpcDutiesLocked()
    {
        foreach (var npc in _npcs.Values)
        {
            if (npc.AggroCharacterId.HasValue || npc.RespawnSecondsRemaining > 0f)
            {
                continue;
            }

            var entry = NpcDutyRules.ResolveScheduleEntry(npc.Schedule, _worldTimeOfDayHours);
            if (entry is not null)
            {
                NpcDutyRules.ApplyDutyTargets(npc, entry);
            }
        }
    }

    private void StepCombatAggroLocked(NpcActor npc, Guid aggroCharacterId, float dt)
    {
        SimulatedPlayer? target = null;
        foreach (var player in _players.Values)
        {
            if (player.Character.Id == aggroCharacterId)
            {
                target = player;
                break;
            }
        }

        if (target is null ||
            target.RespawnSecondsRemaining > 0f ||
            !string.Equals(target.Character.ZoneId, npc.ZoneId, StringComparison.OrdinalIgnoreCase))
        {
            npc.AggroCharacterId = null;
            return;
        }

        var isGuard = string.Equals(npc.Role, NpcRoles.Guard, StringComparison.OrdinalIgnoreCase);
        if (isGuard)
        {
            var dxHome = target.Character.X - npc.HomeX;
            var dyHome = target.Character.Y - npc.HomeY;
            var homeDist = MathF.Sqrt(dxHome * dxHome + dyHome * dyHome);
            if (homeDist > npc.GuardRadius + 1.5f &&
                !GuardRules.ShouldAggro(GetVandalismScoreLocked(aggroCharacterId), _npcAdmin.GuardAggroThreshold))
            {
                npc.AggroCharacterId = null;
                return;
            }
        }

        if (string.Equals(npc.AiBehavior, NpcAiBehaviors.Flee, StringComparison.OrdinalIgnoreCase) ||
            (npc.MaxHealth > 0.01f && npc.Health / npc.MaxHealth <= npc.FleeHealthRatio &&
             string.Equals(npc.AiBehavior, NpcAiBehaviors.Flee, StringComparison.OrdinalIgnoreCase)))
        {
            StepFleeFromLocked(npc, target, dt);
            return;
        }

        var isVermin = string.Equals(npc.Role, NpcRoles.Vermin, StringComparison.OrdinalIgnoreCase);
        var isBeast = string.Equals(npc.Role, NpcRoles.SacredBeast, StringComparison.OrdinalIgnoreCase);
        var chaseSpeed = isGuard
            ? GuardRules.GuardChaseSpeed
            : isBeast
                ? GuardRules.VerminChaseSpeed * 1.05f
                : isVermin
                    ? GuardRules.VerminChaseSpeed
                    : GuardRules.VerminChaseSpeed;
        var standoff = isGuard
            ? GuardRules.GuardStandoffDistance
            : GuardRules.VerminStandoffDistance;
        var attackRange = isGuard ? GuardRules.GuardAttackRange : GuardRules.VerminAttackRange;
        var danger = SacredValleyZoneCatalog.GetDangerMultiplier(npc.ZoneId);
        var attackDamage = (isGuard ? GuardRules.GuardAttackDamage : GuardRules.VerminAttackDamage) * danger;
        var attackCooldown = isGuard ? GuardRules.GuardAttackCooldown : GuardRules.VerminAttackCooldown;

        npc.CurrentDuty = isGuard ? NpcDutyKinds.Patrol : npc.CurrentDuty;
        npc.TargetX = target.Character.X;
        npc.TargetY = target.Character.Y;
        // Small beasts chase in XY on their floor; large may pursue vertically.
        npc.TargetZ = npc.IsLarge || GuardRules.IsWithinVerticalReach(npc, target.Character.Z)
            ? target.Character.Z
            : npc.Z;
        NpcDutyRules.StepTowardTarget(npc, dt, chaseSpeed, stopDistance: standoff);

        var dx = target.Character.X - npc.X;
        var dy = target.Character.Y - npc.Y;
        var dist = MathF.Sqrt(dx * dx + dy * dy);
        if (dist <= attackRange &&
            GuardRules.IsWithinVerticalReach(npc, target.Character.Z) &&
            npc.AttackCooldownRemaining <= 0f)
        {
            ApplyDamageToPlayerLocked(
                target,
                AuraAspects.Force,
                attackDamage,
                casterCoreDensity: (isGuard ? 40f : 10f) * danger,
                powerMultiplier: 1f,
                aspectPotency: 1f,
                DateTime.UtcNow);
            npc.AttackCooldownRemaining = attackCooldown;
        }
    }

    private void StepHostileAiLocked(NpcActor npc, float dt)
    {
        SimulatedPlayer? nearest = null;
        var best = MathF.Max(0.5f, npc.AggroRadius);
        foreach (var player in _players.Values)
        {
            if (player.RespawnSecondsRemaining > 0f ||
                !string.Equals(player.Character.ZoneId, npc.ZoneId, StringComparison.OrdinalIgnoreCase) ||
                !GuardRules.IsWithinVerticalReach(npc, player.Character.Z))
            {
                continue;
            }

            var dx = player.Character.X - npc.X;
            var dy = player.Character.Y - npc.Y;
            var dist = MathF.Sqrt(dx * dx + dy * dy);
            if (dist < best)
            {
                best = dist;
                nearest = player;
            }
        }

        if (nearest is null)
        {
            // Patrol leash around home using PatrolRadius.
            var leash = MathF.Max(1f, npc.PatrolRadius);
            var hx = npc.X - npc.HomeX;
            var hy = npc.Y - npc.HomeY;
            if (hx * hx + hy * hy > leash * leash)
            {
                npc.TargetX = npc.HomeX;
                npc.TargetY = npc.HomeY;
                npc.TargetZ = npc.HomeZ;
            }

            NpcDutyRules.StepTowardTarget(npc, dt, 0.9f);
            return;
        }

        if (string.Equals(npc.AiBehavior, NpcAiBehaviors.Flee, StringComparison.OrdinalIgnoreCase))
        {
            StepFleeFromLocked(npc, nearest, dt);
            return;
        }

        if (string.Equals(npc.AiBehavior, NpcAiBehaviors.Aggressive, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(npc.AiBehavior, NpcAiBehaviors.CallFriend, StringComparison.OrdinalIgnoreCase) ||
            npc.IsHostile)
        {
            npc.AggroCharacterId = nearest.Character.Id;
            if (string.Equals(npc.AiBehavior, NpcAiBehaviors.CallFriend, StringComparison.OrdinalIgnoreCase))
            {
                CallFriendsLocked(npc, nearest.Character.Id);
            }

            StepCombatAggroLocked(npc, nearest.Character.Id, dt);
            return;
        }

        // Retaliate without current aggro: wander home.
        npc.TargetX = npc.HomeX;
        npc.TargetY = npc.HomeY;
        npc.TargetZ = npc.HomeZ;
        NpcDutyRules.StepTowardTarget(npc, dt, 0.9f);
    }

    private void StepFleeFromLocked(NpcActor npc, SimulatedPlayer threat, float dt)
    {
        var dx = npc.X - threat.Character.X;
        var dy = npc.Y - threat.Character.Y;
        var len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 0.05f)
        {
            dx = 1f;
            dy = 0f;
            len = 1f;
        }

        npc.TargetX = npc.X + dx / len * 4f;
        npc.TargetY = npc.Y + dy / len * 4f;
        npc.TargetZ = npc.Z;
        NpcDutyRules.StepTowardTarget(npc, dt, 2.2f);
    }

    private void CallFriendsLocked(NpcActor caller, Guid targetCharacterId)
    {
        foreach (var ally in _npcs.Values)
        {
            if (ally.Id == caller.Id ||
                ally.RespawnSecondsRemaining > 0f ||
                !string.Equals(ally.TemplateId, caller.TemplateId, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(ally.ZoneId, caller.ZoneId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var dx = ally.X - caller.X;
            var dy = ally.Y - caller.Y;
            if (dx * dx + dy * dy <= caller.AggroRadius * caller.AggroRadius * 4f &&
                GuardRules.IsWithinVerticalReach(ally, caller.Z))
            {
                ally.AggroCharacterId = targetCharacterId;
            }
        }
    }

    private float GetVandalismScoreLocked(Guid characterId) =>
        _vandalismByCharacter.TryGetValue(characterId, out var score) ? score : 0f;

    private void RegisterHomeVandalismLocked(SimulatedPlayer? striker, WorldTile tile, bool destroyed)
    {
        if (striker is null)
        {
            return;
        }

        if (!GuardRules.IsInsideHome(
                NpcCatalog.SacredPavilionHome,
                tile.ZoneId,
                tile.TileX + 0.5f,
                tile.TileY + 0.5f,
                tile.Z))
        {
            return;
        }

        // Only structure tiles count as vandalism (not outdoor flora props).
        if (!IsStructureTile(tile.TileType))
        {
            return;
        }

        var id = striker.Character.Id;
        var next = GuardRules.ApplyStructureDamage(GetVandalismScoreLocked(id), destroyed);
        _vandalismByCharacter[id] = next;

        if (!GuardRules.ShouldAggro(next, _npcAdmin.GuardAggroThreshold))
        {
            return;
        }

        foreach (var npc in _npcs.Values)
        {
            if (!string.Equals(npc.Role, NpcRoles.Guard, StringComparison.OrdinalIgnoreCase) ||
                npc.RespawnSecondsRemaining > 0f ||
                !string.Equals(npc.ZoneId, tile.ZoneId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var dx = (tile.TileX + 0.5f) - npc.X;
            var dy = (tile.TileY + 0.5f) - npc.Y;
            if (dx * dx + dy * dy <= npc.GuardRadius * npc.GuardRadius)
            {
                npc.AggroCharacterId = id;
            }
        }
    }

    private static bool IsStructureTile(string tileType) =>
        tileType is WorldTileTypes.StoneWall or WorldTileTypes.WoodWall or WorldTileTypes.StoneFloor
            or WorldTileTypes.WoodFloor or WorldTileTypes.Railing
            or WorldTileTypes.StairsNorth or WorldTileTypes.StairsSouth
            or WorldTileTypes.StairsEast or WorldTileTypes.StairsWest;

    private void ApplyDamageToNpcsAlongRayLocked(
        SimulatedPlayer caster,
        PlayerCore casterCore,
        string attackAspect,
        float baseDamage,
        float powerMultiplier,
        float aspectPotency,
        float dirX,
        float dirY,
        float clippedRange,
        DateTime now,
        string? physicalDamageType)
    {
        var ch = caster.Character;
        foreach (var npc in _npcs.Values)
        {
            if (npc.RespawnSecondsRemaining > 0f ||
                npc.Health <= 0.05f ||
                !string.Equals(npc.ZoneId, ch.ZoneId, StringComparison.OrdinalIgnoreCase) ||
                MathF.Abs(npc.Z - ch.Z) > 0.85f)
            {
                continue;
            }

            var toX = npc.X - ch.X;
            var toY = npc.Y - ch.Y;
            var proj = toX * dirX + toY * dirY;
            if (proj < 0.1f || proj > clippedRange + 0.35f)
            {
                continue;
            }

            var perpX = toX - dirX * proj;
            var perpY = toY - dirY * proj;
            if (perpX * perpX + perpY * perpY <= 0.65f * 0.65f)
            {
                ApplyDamageToNpcLocked(
                    npc,
                    caster,
                    attackAspect,
                    baseDamage,
                    casterCore.CoreDensity,
                    powerMultiplier,
                    aspectPotency,
                    now,
                    physicalDamageType);
            }
        }
    }

    private void ApplyDamageToNpcsInAreaLocked(
        Guid? casterCharacterId,
        string zoneId,
        float centerX,
        float centerY,
        float centerZ,
        float radius,
        string attackAspect,
        float baseDamage,
        float casterCoreDensity,
        float powerMultiplier,
        float aspectPotency,
        DateTime now,
        string? physicalDamageType,
        SimulatedPlayer? caster)
    {
        foreach (var npc in _npcs.Values)
        {
            if (npc.RespawnSecondsRemaining > 0f ||
                npc.Health <= 0.05f ||
                !string.Equals(npc.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase) ||
                MathF.Abs(npc.Z - centerZ) > 0.95f)
            {
                continue;
            }

            var dx = npc.X - centerX;
            var dy = npc.Y - centerY;
            if (dx * dx + dy * dy > radius * radius)
            {
                continue;
            }

            ApplyDamageToNpcLocked(
                npc,
                caster,
                attackAspect,
                baseDamage,
                casterCoreDensity,
                powerMultiplier,
                aspectPotency,
                now,
                physicalDamageType);
        }
    }

    private void ApplyDamageToNpcLocked(
        NpcActor npc,
        SimulatedPlayer? caster,
        string attackAspect,
        float baseDamage,
        float casterCoreDensity,
        float powerMultiplier,
        float aspectPotency,
        DateTime now,
        string? physicalDamageType)
    {
        var (damage, effTag) = CombatRules.ComputeDamage(
            baseDamage,
            casterCoreDensity,
            powerMultiplier,
            aspectPotency,
            attackAspect,
            DamageTargetMaterial.Player,
            tuning: _tuning,
            physicalDamageType: physicalDamageType);

        npc.Health = MathF.Max(0f, npc.Health - damage);
        EmitDamageEventLocked(npc.ZoneId, npc.X, npc.Y, npc.Z + 0.4f, damage, attackAspect, "Npc", effTag);

        if (caster is not null)
        {
            // Retaliate / CallFriend / Aggressive: pick up aggro when struck.
            if (!string.Equals(npc.AiBehavior, NpcAiBehaviors.Flee, StringComparison.OrdinalIgnoreCase))
            {
                npc.AggroCharacterId = caster.Character.Id;
                if (string.Equals(npc.AiBehavior, NpcAiBehaviors.CallFriend, StringComparison.OrdinalIgnoreCase))
                {
                    CallFriendsLocked(npc, caster.Character.Id);
                }
            }
            else
            {
                // Flee on hit.
                npc.AggroCharacterId = caster.Character.Id;
            }

            // Attacking a guard or citizen sparks light vandalism / hostility.
            if (string.Equals(npc.Role, NpcRoles.Guard, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(npc.Role, NpcRoles.Villager, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(npc.Role, NpcRoles.Farmer, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(npc.Role, NpcRoles.Crafter, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(npc.Role, NpcRoles.Merchant, StringComparison.OrdinalIgnoreCase))
            {
                var id = caster.Character.Id;
                _vandalismByCharacter[id] = GetVandalismScoreLocked(id) + GuardRules.DamagePoints;
                foreach (var guard in _npcs.Values)
                {
                    if (string.Equals(guard.Role, NpcRoles.Guard, StringComparison.OrdinalIgnoreCase) &&
                        guard.RespawnSecondsRemaining <= 0f)
                    {
                        var gdx = guard.X - npc.X;
                        var gdy = guard.Y - npc.Y;
                        if (gdx * gdx + gdy * gdy <= guard.GuardRadius * guard.GuardRadius)
                        {
                            guard.AggroCharacterId = id;
                        }
                    }
                }
            }
        }

        if (npc.Health > 0.05f)
        {
            return;
        }

        npc.Health = 0f;
        npc.RespawnSecondsRemaining = NpcRespawnSeconds;
        npc.AggroCharacterId = null;

        if (caster is not null)
        {
            // Admin/template loot table wins when configured; otherwise role defaults (NpcLootRules).
            if (npc.Loot.Count > 0)
            {
                DropNpcLootLocked(npc, caster);
            }
            else
            {
                SpawnNpcKillLootLocked(npc, caster);
            }

            if (npc.KillXp > 0.01f)
            {
                GrantSkillXpLocked(caster, SkillActionKinds.MeleeHit, difficultyScale: MathF.Max(0.25f, npc.KillXp / 10f));
            }

            if (QuestRules.TryRegisterKill(caster.Character, npc.TemplateId, out var celebration))
            {
                caster.IsDirtyForPersistence = true;
                if (!string.IsNullOrWhiteSpace(celebration))
                {
                    EnqueueCelebrationLocked(caster, "Quest", "Quest Progress", celebration!);
                }
            }
        }
        else
        {
            SpawnNpcKillLootLocked(npc, killer: null);
        }
    }

    private void DropNpcLootLocked(NpcActor npc, SimulatedPlayer killer)
    {
        if (npc.Loot.Count == 0)
        {
            return;
        }

        var pickupParts = new List<string>();
        var offset = 0;
        foreach (var line in npc.Loot)
        {
            if (line.DropChance <= 0f || _npcLootRng.NextDouble() > line.DropChance)
            {
                continue;
            }

            var min = Math.Max(0, line.MinQuantity);
            var max = Math.Max(min, line.MaxQuantity);
            var qty = min == max ? min : _npcLootRng.Next(min, max + 1);
            if (_tuning.LootDropRateMultiplier is > 0f and not 1f)
            {
                qty = Math.Max(1, (int)MathF.Round(qty * _tuning.LootDropRateMultiplier));
            }

            if (qty <= 0)
            {
                continue;
            }

            var x = npc.X + 0.2f + offset * 0.3f;
            var y = npc.Y + 0.15f;
            DepositAutoLootLocked(killer, line.ItemDefinitionId, qty, x, y, npc.Z, pickupParts);
            offset++;
        }

        EnqueuePickupToastLocked(killer, pickupParts);
        killer.IsDirtyForPersistence = true;
    }

    private List<WorldNpcSnapshot> GetVisibleNpcsLocked(SimulatedPlayer viewer, int perceptionRadius)
    {
        InitializeStarterNpcsLocked();
        var list = new List<WorldNpcSnapshot>();
        foreach (var npc in _npcs.Values)
        {
            if (!npc.Chunk.IsWithinNeighborhood(viewer.CurrentChunk, perceptionRadius))
            {
                continue;
            }

            list.Add(npc.ToSnapshot());
        }

        return list;
    }

    public NpcInteractResult TalkToNpc(string connectionId, Guid npcId)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return new NpcInteractResult(false, "No active character session.");
            }

            InitializeStarterNpcsLocked();
            if (!_npcs.TryGetValue(npcId, out var npc) ||
                npc.RespawnSecondsRemaining > 0f ||
                !npc.CanTalk)
            {
                return new NpcInteractResult(false, "Nobody answers.");
            }

            if (!string.Equals(npc.ZoneId, player.Character.ZoneId, StringComparison.OrdinalIgnoreCase) ||
                !IsWithinNpcReach(player.Character, npc))
            {
                return new NpcInteractResult(false, "Too far to talk.");
            }

            var available = new List<QuestLogEntrySnapshot>();
            var active = new List<QuestLogEntrySnapshot>();
            foreach (var questId in npc.OfferedQuestIds)
            {
                var def = QuestCatalog.Get(questId);
                if (def is null || def.IsInvisible)
                {
                    continue; // Never advertise invisible quests.
                }

                if (!QuestCatalog.IsEligibleToOffer(player.Character, def))
                {
                    continue;
                }

                var rows = QuestCatalog.ParseProgress(player.Character.QuestProgressJson);
                var row = rows.FirstOrDefault(r =>
                    string.Equals(r.QuestId, questId, StringComparison.OrdinalIgnoreCase));
                var status = row?.Status ?? QuestStatuses.Available;
                var progress = row?.Progress ?? 0;
                var snap = new QuestLogEntrySnapshot(
                    questId,
                    def.Title,
                    def.Description,
                    def.Kind,
                    status,
                    progress,
                    def.RequiredCount,
                    npc.Name);

                if (string.Equals(status, QuestStatuses.Active, StringComparison.OrdinalIgnoreCase))
                {
                    active.Add(snap);
                }
                else if (!string.Equals(status, QuestStatuses.Completed, StringComparison.OrdinalIgnoreCase))
                {
                    available.Add(snap);
                }
            }

            IReadOnlyList<ShopOfferSnapshot>? offers = null;
            if (npc.OffersShop && !string.IsNullOrWhiteSpace(npc.ShopId) &&
                _npcAdmin.ResolveShopDefinition(npc.ShopId) is { } shop)
            {
                EnsureShopStockLocked(shop);
                offers = ShopRules.BuildOffers(
                    shop,
                    id => _itemCatalog.TryGetValue(id, out var def) ? def.Name : id,
                    _shopStock[shop.Id]);
            }

            // Teachers only teach during daytime Teach duty (or always if already at post).
            var teachOffers = BuildTeachOffersLocked(player.Character, npc);

            var greeting = npc.Greeting;
            if (string.Equals(npc.CurrentDuty, NpcDutyKinds.Sleep, StringComparison.OrdinalIgnoreCase))
            {
                greeting = $"{npc.Name} is asleep at home. Come back after dawn.";
                teachOffers = Array.Empty<NpcTeachOfferSnapshot>();
            }

            return new NpcInteractResult(
                Success: true,
                Message: greeting,
                NpcId: npc.Id,
                NpcName: npc.Name,
                Role: npc.Role,
                OffersShop: npc.OffersShop,
                ShopId: npc.ShopId,
                AvailableQuests: available,
                ActiveQuests: active,
                ShopOffers: offers,
                QuestLog: QuestRules.BuildVisibleQuestLog(
                    player.Character,
                    templateId => _npcs.Values.FirstOrDefault(n =>
                        string.Equals(n.TemplateId, templateId, StringComparison.OrdinalIgnoreCase))?.Name),
                TeachOffers: teachOffers.Count > 0 ? teachOffers : null);
        }
    }

    private IReadOnlyList<NpcTeachOfferSnapshot> BuildTeachOffersLocked(PlayerCharacter character, NpcActor npc)
    {
        var offers = new List<NpcTeachOfferSnapshot>();

        foreach (var recipeId in npc.TeachRecipeIds)
        {
            var recipe = CraftRecipeCatalog.GetRecipe(recipeId);
            if (recipe is null)
            {
                continue;
            }

            var known = CraftRecipeCatalog.GetDiscoveredRecipeIds(character)
                .Contains(recipeId);
            offers.Add(new NpcTeachOfferSnapshot(
                Kind: NpcTeachKinds.Recipe,
                Id: recipe.Id,
                Label: recipe.Name,
                Summary: "A craft pattern taught by hand — not a street rumor.",
                AlreadyKnown: known));
        }

        foreach (var techId in npc.TeachTechniqueIds)
        {
            var bp = TechniqueCatalog.GetById(techId);
            if (bp is null)
            {
                continue;
            }

            var known = DiscoveryArts.HasTechnique(character, bp.Id);
            var unlocked = FactionReputationRules.HasTeachUnlock(character, bp.Id);
            string? locked = null;
            var fee = 0;
            if (!known && !unlocked)
            {
                if (npc.TeachFeeScales > 0)
                {
                    fee = npc.TeachFeeScales;
                }
                else
                {
                    locked = "Complete their lesson quest (or bring a primer) first.";
                }
            }

            offers.Add(new NpcTeachOfferSnapshot(
                Kind: NpcTeachKinds.Technique,
                Id: bp.Id,
                Label: bp.Name,
                Summary: $"{bp.Aspect} {bp.TechniqueType} — lesson outline only; resonance is yours.",
                AlreadyKnown: known,
                FeeScales: fee,
                LockedReason: locked));
        }

        foreach (var cyclingId in npc.TeachCyclingIds)
        {
            if (!CyclingTechniques.IsValid(cyclingId))
            {
                continue;
            }

            var def = CyclingTechniques.Get(cyclingId);
            var known = DiscoveryArts.HasCycling(character, def.Id);
            var unlocked = FactionReputationRules.HasTeachUnlock(character, def.Id);
            string? locked = null;
            var fee = 0;
            if (!known && !unlocked)
            {
                if (npc.TeachFeeScales > 0)
                {
                    fee = npc.TeachFeeScales;
                }
                else
                {
                    locked = "Unlock via lesson quest or found book first.";
                }
            }
            else if (!known && unlocked && npc.TeachFeeScales > 0)
            {
                fee = npc.TeachFeeScales;
            }

            offers.Add(new NpcTeachOfferSnapshot(
                Kind: NpcTeachKinds.Cycling,
                Id: def.Id,
                Label: def.DisplayName,
                Summary: "A cycling method — feel the cadence yourself after it's unlocked.",
                AlreadyKnown: known,
                FeeScales: fee,
                LockedReason: locked));
        }

        if (!string.IsNullOrWhiteSpace(npc.TeachClanId) &&
            AffiliationCatalog.Get(npc.TeachClanId) is { Kind: AffiliationKind.Clan } clan)
        {
            var primary = FactionReputationRules.GetPrimaryFactionId(character);
            var known = string.Equals(primary, clan.Id, StringComparison.OrdinalIgnoreCase);
            var canJoin = FactionReputationRules.CanJoin(character, clan.Id, out var joinReason);
            offers.Add(new NpcTeachOfferSnapshot(
                Kind: NpcTeachKinds.ClanPath,
                Id: clan.Id,
                Label: clan.PathName,
                Summary: $"{clan.Name}: single primary Path. Finish join quest or earn rep first.",
                AlreadyKnown: known,
                LockedReason: known || canJoin ? null : joinReason));
        }

        if (!string.IsNullOrWhiteSpace(npc.TeachSchoolId) &&
            AffiliationCatalog.Get(npc.TeachSchoolId) is { Kind: AffiliationKind.School } school)
        {
            var primary = FactionReputationRules.GetPrimaryFactionId(character);
            var known = string.Equals(primary, school.Id, StringComparison.OrdinalIgnoreCase);
            var canJoin = FactionReputationRules.CanJoin(character, school.Id, out var joinReason);
            offers.Add(new NpcTeachOfferSnapshot(
                Kind: NpcTeachKinds.SchoolPath,
                Id: school.Id,
                Label: school.PathName,
                Summary: $"{school.Name}: single primary Path. Join quest or rep grind required.",
                AlreadyKnown: known,
                LockedReason: known || canJoin ? null : joinReason));
        }

        return offers;
    }

    /// <summary>
    /// Learn a recipe / technique / cycling method / Path from a teacher NPC (Talk → Learn).
    /// </summary>
    public NpcInteractResult LearnFromNpc(string connectionId, Guid npcId, string teachKind, string teachId)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return new NpcInteractResult(false, "No active character session.");
            }

            InitializeStarterNpcsLocked();
            if (!_npcs.TryGetValue(npcId, out var npc) ||
                npc.RespawnSecondsRemaining > 0f ||
                !npc.CanTalk)
            {
                return new NpcInteractResult(false, "Nobody answers.");
            }

            if (!string.Equals(npc.ZoneId, player.Character.ZoneId, StringComparison.OrdinalIgnoreCase) ||
                !IsWithinNpcReach(player.Character, npc))
            {
                return new NpcInteractResult(false, "Too far to learn.");
            }

            if (string.Equals(npc.CurrentDuty, NpcDutyKinds.Sleep, StringComparison.OrdinalIgnoreCase))
            {
                return new NpcInteractResult(false, $"{npc.Name} is asleep. Return after dawn.", npc.Id, npc.Name, npc.Role);
            }

            var kind = teachKind?.Trim() ?? string.Empty;
            var id = teachId?.Trim() ?? string.Empty;
            var ch = player.Character;
            string message;

            if (string.Equals(kind, NpcTeachKinds.Recipe, StringComparison.OrdinalIgnoreCase))
            {
                if (!npc.TeachRecipeIds.Any(r => string.Equals(r, id, StringComparison.OrdinalIgnoreCase)))
                {
                    return new NpcInteractResult(false, "They will not share that pattern.", npc.Id, npc.Name, npc.Role);
                }

                if (!CraftRecipeCatalog.TryMarkDiscovered(ch, id))
                {
                    message = "You already know that craft pattern.";
                }
                else
                {
                    var recipe = CraftRecipeCatalog.GetRecipe(id);
                    message = $"{npc.Name} teaches you {recipe?.Name ?? id}. Hands remember what ledgers forget.";
                    player.IsDirtyForPersistence = true;
                }
            }
            else if (string.Equals(kind, NpcTeachKinds.Technique, StringComparison.OrdinalIgnoreCase))
            {
                if (!npc.TeachTechniqueIds.Any(t => string.Equals(t, id, StringComparison.OrdinalIgnoreCase)))
                {
                    return new NpcInteractResult(false, "They will not outline that technique.", npc.Id, npc.Name, npc.Role);
                }

                if (DiscoveryArts.HasTechnique(ch, id))
                {
                    message = "You already carry that technique outline.";
                }
                else if (!FactionReputationRules.HasTeachUnlock(ch, id) && npc.TeachFeeScales <= 0)
                {
                    return new NpcInteractResult(
                        false,
                        "Complete their lesson quest or bring a primer before they will sketch that move.",
                        npc.Id, npc.Name, npc.Role);
                }
                else if (!FactionReputationRules.HasTeachUnlock(ch, id) &&
                         npc.TeachFeeScales > 0 &&
                         !TrySpendScalesLocked(player, npc.TeachFeeScales, out var feeMsg))
                {
                    return new NpcInteractResult(false, feeMsg, npc.Id, npc.Name, npc.Role);
                }
                else if (!DiscoveryArts.TryDiscoverTechnique(ch, id))
                {
                    message = "You already carry that technique outline.";
                }
                else
                {
                    var bp = TechniqueCatalog.GetById(id);
                    message = $"{npc.Name} sketches {bp?.Name ?? id}. Your PersonalPathSignature still decides the true line.";
                    player.IsDirtyForPersistence = true;
                }
            }
            else if (string.Equals(kind, NpcTeachKinds.Cycling, StringComparison.OrdinalIgnoreCase))
            {
                if (!npc.TeachCyclingIds.Any(c => string.Equals(c, id, StringComparison.OrdinalIgnoreCase)))
                {
                    return new NpcInteractResult(false, "They will not teach that cycling method.", npc.Id, npc.Name, npc.Role);
                }

                if (DiscoveryArts.HasCycling(ch, id))
                {
                    message = "You already know that cycling method.";
                }
                else if (!FactionReputationRules.HasTeachUnlock(ch, id) && npc.TeachFeeScales <= 0)
                {
                    return new NpcInteractResult(
                        false,
                        "Unlock that cadence with a lesson quest or found book first.",
                        npc.Id, npc.Name, npc.Role);
                }
                else if (npc.TeachFeeScales > 0 &&
                         !TrySpendScalesLocked(player, npc.TeachFeeScales, out var cycleFeeMsg))
                {
                    return new NpcInteractResult(false, cycleFeeMsg, npc.Id, npc.Name, npc.Role);
                }
                else if (!DiscoveryArts.TryDiscoverCycling(ch, id))
                {
                    message = "You already know that cycling method.";
                }
                else
                {
                    var def = CyclingTechniques.Get(id);
                    message = $"{npc.Name} unlocks {def.DisplayName}. Find the cadence on the Paper Doll — no wiki for the feel.";
                    player.IsDirtyForPersistence = true;
                }
            }
            else if (string.Equals(kind, NpcTeachKinds.ClanPath, StringComparison.OrdinalIgnoreCase))
            {
                if (!string.Equals(npc.TeachClanId, id, StringComparison.OrdinalIgnoreCase) ||
                    AffiliationCatalog.Get(id) is not { Kind: AffiliationKind.Clan })
                {
                    return new NpcInteractResult(false, "They cannot induct you into that clan Path.", npc.Id, npc.Name, npc.Role);
                }

                if (!FactionReputationRules.TrySetPrimaryFaction(ch, id, out message))
                {
                    return new NpcInteractResult(false, message, npc.Id, npc.Name, npc.Role);
                }

                ApplyAffiliationPathGoalLocked(ch);
                message = $"{npc.Name} inducts you — primary Path set. Core stays Pure until you cycle the aspects.";
                player.IsDirtyForPersistence = true;
            }
            else if (string.Equals(kind, NpcTeachKinds.SchoolPath, StringComparison.OrdinalIgnoreCase))
            {
                if (!string.Equals(npc.TeachSchoolId, id, StringComparison.OrdinalIgnoreCase) ||
                    AffiliationCatalog.Get(id) is not { Kind: AffiliationKind.School })
                {
                    return new NpcInteractResult(false, "They cannot enroll you in that school Path.", npc.Id, npc.Name, npc.Role);
                }

                if (!FactionReputationRules.TrySetPrimaryFaction(ch, id, out message))
                {
                    return new NpcInteractResult(false, message, npc.Id, npc.Name, npc.Role);
                }

                ApplyAffiliationPathGoalLocked(ch);
                message = $"{npc.Name} enrolls you as primary affiliation. Peak aura will pull harder than basin air.";
                player.IsDirtyForPersistence = true;
            }
            else
            {
                return new NpcInteractResult(false, "Unknown teaching.", npc.Id, npc.Name, npc.Role);
            }

            return new NpcInteractResult(
                true,
                message,
                npc.Id,
                npc.Name,
                npc.Role,
                TeachOffers: BuildTeachOffersLocked(ch, npc));
        }
    }

    private static void ApplyAffiliationPathGoalLocked(PlayerCharacter ch)
    {
        var goalJson = AffiliationCatalog.BuildPathGoalJson(ch.ClanId, ch.SchoolId);
        var core = ch.EnsureActiveCore();
        core.TargetAspectRatioJson = goalJson;
        ch.SyncMirrorsFromActiveCore();
    }

    private bool TrySpendScalesLocked(SimulatedPlayer player, int amount, out string message)
    {
        if (amount <= 0)
        {
            message = string.Empty;
            return true;
        }

        var inv = InventoryForLocked(player);
        if (!inv.TrySpend(ShopCatalog.CurrencyItemId, amount).Success)
        {
            message = $"Need {amount} Lowgrade Scales.";
            return false;
        }

        message = string.Empty;
        return true;
    }

    public NpcInteractResult AcceptNpcQuest(string connectionId, Guid npcId, string questId)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return new NpcInteractResult(false, "No active character session.");
            }

            InitializeStarterNpcsLocked();
            if (!_npcs.TryGetValue(npcId, out var npc) || !IsWithinNpcReach(player.Character, npc))
            {
                return new NpcInteractResult(false, "Too far.");
            }

            if (!npc.OfferedQuestIds.Any(q => string.Equals(q, questId, StringComparison.OrdinalIgnoreCase)))
            {
                return new NpcInteractResult(false, "They are not offering that.");
            }

            if (!QuestRules.TryAccept(player.Character, questId, out var message, out _))
            {
                return new NpcInteractResult(false, message, npc.Id, npc.Name, npc.Role);
            }

            player.IsDirtyForPersistence = true;
            return new NpcInteractResult(true, message, npc.Id, npc.Name, npc.Role);
        }
    }

    public NpcInteractResult TurnInNpcQuest(string connectionId, Guid npcId, string questId)
    {
        lock (_simLock)
        {
            return TurnInNpcQuestLocked(connectionId, npcId, questId);
        }
    }

    private NpcInteractResult TurnInNpcQuestLocked(string connectionId, Guid npcId, string questId)
    {
        if (!_players.TryGetValue(connectionId, out var player))
        {
            return new NpcInteractResult(false, "No active character session.");
        }

        InitializeStarterNpcsLocked();
        if (!_npcs.TryGetValue(npcId, out var npc) || !IsWithinNpcReach(player.Character, npc))
        {
            return new NpcInteractResult(false, "Too far.");
        }

        var def = QuestCatalog.Get(questId);
        if (def is null)
        {
            return new NpcInteractResult(false, "Unknown quest.");
        }

        // Invisible turn-ins allowed at the silent giver even though never offered in UI.
        var isOffered = npc.OfferedQuestIds.Any(q =>
            string.Equals(q, questId, StringComparison.OrdinalIgnoreCase));
        var isInvisibleHere = def.IsInvisible &&
            string.Equals(def.GiverNpcTemplateId, npc.TemplateId, StringComparison.OrdinalIgnoreCase);
        if (!isOffered && !isInvisibleHere)
        {
            return new NpcInteractResult(false, "They cannot settle that task.");
        }

        var inv = InventoryForLocked(player);
        bool Spend(string itemId, int qty) => inv.TrySpend(itemId, qty).Success;
        bool GrantItem(string itemId, int qty) =>
            inv.TryDeposit(itemId, qty, player.Character.X, player.Character.Y, player.Character.Z).Success;
        bool GrantScales(int qty) =>
            inv.TryDeposit(ShopCatalog.CurrencyItemId, qty, player.Character.X, player.Character.Y, player.Character.Z).Success;

        string message;
        var ok = false;
        var newlyDiscovered = false;
        if (string.Equals(def.Kind, QuestKinds.Kill, StringComparison.OrdinalIgnoreCase))
        {
            ok = QuestRules.TryCompleteKillQuest(player.Character, def, GrantItem, GrantScales, out message);
        }
        else if (string.Equals(def.Kind, QuestKinds.Reveal, StringComparison.OrdinalIgnoreCase))
        {
            ok = QuestRules.TryCompleteRevealQuest(
                player.Character,
                def,
                npc.Name,
                GrantItem,
                GrantScales,
                out message,
                out _);
        }
        else
        {
            ok = QuestRules.TryDeliver(
                player.Character,
                def,
                Spend,
                GrantItem,
                GrantScales,
                out message,
                out newlyDiscovered);
        }

        if (!ok)
        {
            return new NpcInteractResult(false, message, npc.Id, npc.Name, npc.Role);
        }

        player.IsDirtyForPersistence = true;
        if (newlyDiscovered || def.IsInvisible)
        {
            EnqueueCelebrationLocked(player, "Quest", def.Title, message);
        }
        else
        {
            EnqueueCelebrationLocked(player, "Quest", "Quest Complete", message);
        }

        return new NpcInteractResult(true, message, npc.Id, npc.Name, npc.Role);
    }

    /// <summary>
    /// Silent gift path for invisible deliver quests (and optional visible deliver turn-in without quest id).
    /// </summary>
    public NpcInteractResult OfferGiftToNpc(string connectionId, Guid npcId, string itemDefinitionId, int quantity)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return new NpcInteractResult(false, "No active character session.");
            }

            InitializeStarterNpcsLocked();
            if (!_npcs.TryGetValue(npcId, out var npc) || !IsWithinNpcReach(player.Character, npc))
            {
                return new NpcInteractResult(false, "Too far.");
            }

            // Prefer matching an invisible deliver quest at this giver.
            foreach (var def in QuestCatalog.GetOfferedByTemplate(npc.TemplateId))
            {
                if (!def.IsInvisible ||
                    !string.Equals(def.DeliverItemDefinitionId, itemDefinitionId, StringComparison.OrdinalIgnoreCase) ||
                    quantity < def.RequiredCount)
                {
                    continue;
                }

                return TurnInNpcQuestLocked(connectionId, npcId, def.Id);
            }

            if (SacredBeastCatalog.IsSacredBeastRole(npc.Role))
            {
                return TryTameSacredBeastLocked(player, npc, itemDefinitionId, quantity);
            }

            return new NpcInteractResult(false, $"{npc.Name} has no use for that right now.");
        }
    }

    private NpcInteractResult TryTameSacredBeastLocked(
        SimulatedPlayer player,
        NpcActor npc,
        string itemDefinitionId,
        int quantity)
    {
        var spec = SacredBeastCatalog.GetByTemplate(npc.TemplateId);
        if (spec is null)
        {
            return new NpcInteractResult(false, $"{npc.Name} cannot be approached that way.", npc.Id, npc.Name, npc.Role);
        }

        if (npc.RespawnSecondsRemaining > 0f || npc.Health <= 0.05f)
        {
            return new NpcInteractResult(false, $"{npc.Name} is not present.", npc.Id, npc.Name, npc.Role);
        }

        var key = (npc.Id, player.Character.Id);
        _beastKindness.TryGetValue(key, out var kindness);

        if (!SacredBeastCatalog.TryEvaluateTame(spec, npc, itemDefinitionId, kindness, out var failReason))
        {
            // Kindness path: still consume a preferred gift to build trust when it matches.
            if (string.Equals(itemDefinitionId, spec.PreferredGiftItemId, StringComparison.OrdinalIgnoreCase) &&
                quantity >= 1 &&
                spec.CanBeTamed)
            {
                var inv = InventoryForLocked(player);
                if (!inv.Has(itemDefinitionId, 1) || !inv.TrySpend(itemDefinitionId, 1).Success)
                {
                    return new NpcInteractResult(false, "You lack that gift.", npc.Id, npc.Name, npc.Role);
                }

                kindness += 1;
                _beastKindness[key] = kindness;
                player.IsDirtyForPersistence = true;
                npc.AggroCharacterId = null; // gift calms briefly
                return new NpcInteractResult(
                    true,
                    $"{npc.Name} takes the offering ({kindness}/{spec.KindnessGiftsRequired} kindness). {failReason}",
                    npc.Id,
                    npc.Name,
                    npc.Role);
            }

            return new NpcInteractResult(false, failReason, npc.Id, npc.Name, npc.Role);
        }

        var spendInv = InventoryForLocked(player);
        if (!spendInv.Has(itemDefinitionId, 1) || !spendInv.TrySpend(itemDefinitionId, 1).Success)
        {
            return new NpcInteractResult(false, "You lack that gift.", npc.Id, npc.Name, npc.Role);
        }

        var companion = SoulsmithCatalog.CreateSoulConstructCompanion(
            player.Character.Id,
            npc.ZoneId,
            npc.X,
            npc.Y,
            npc.Z,
            haulerProfile: spec.CompanionHaulerProfile!,
            name: $"{npc.Name} (Tamed)");
        _worldContainers[companion.Id] = companion;
        _dirtyContainerIds.Add(companion.Id);

        // Despawn beast into companion; respawn timer keeps wildlife scarce.
        npc.Health = 0f;
        npc.RespawnSecondsRemaining = NpcRespawnSeconds * 2f;
        npc.AggroCharacterId = null;
        _beastKindness.Remove(key);
        player.IsDirtyForPersistence = true;

        EnqueueCelebrationLocked(
            player,
            "Companion",
            "Beast Tamed",
            $"{npc.Name} walks with you now.");

        return new NpcInteractResult(
            true,
            $"Tamed {npc.Name} — it will follow and fight beside you.",
            npc.Id,
            npc.Name,
            npc.Role);
    }

    public InventoryActionResult ShopBuy(string connectionId, Guid npcId, string itemDefinitionId, int quantity)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return new InventoryActionResult(false, "No active character session.", null);
            }

            InitializeStarterNpcsLocked();
            if (!_npcs.TryGetValue(npcId, out var npc) ||
                !npc.OffersShop ||
                string.IsNullOrWhiteSpace(npc.ShopId) ||
                !IsWithinNpcReach(player.Character, npc))
            {
                return new InventoryActionResult(false, "No shop here.", BuildInventorySnapshotLocked(player));
            }

            var shop = _npcAdmin.ResolveShopDefinition(npc.ShopId);
            if (shop is null)
            {
                return new InventoryActionResult(false, "Shop missing.", BuildInventorySnapshotLocked(player));
            }

            EnsureShopStockLocked(shop);
            var inv = InventoryForLocked(player);
            var ok = ShopRules.TryBuy(
                shop,
                itemDefinitionId,
                quantity,
                _shopStock[shop.Id],
                (id, qty) => inv.TrySpend(id, qty).Success,
                (id, qty) => inv.TryDeposit(id, qty, player.Character.X, player.Character.Y, player.Character.Z).Success,
                out var message);

            if (ok)
            {
                player.IsDirtyForPersistence = true;
            }

            return new InventoryActionResult(ok, message, BuildInventorySnapshotLocked(player));
        }
    }

    public InventoryActionResult ShopSell(string connectionId, Guid npcId, string itemDefinitionId, int quantity)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return new InventoryActionResult(false, "No active character session.", null);
            }

            InitializeStarterNpcsLocked();
            if (!_npcs.TryGetValue(npcId, out var npc) ||
                !npc.OffersShop ||
                string.IsNullOrWhiteSpace(npc.ShopId) ||
                !IsWithinNpcReach(player.Character, npc))
            {
                return new InventoryActionResult(false, "No shop here.", BuildInventorySnapshotLocked(player));
            }

            var shop = _npcAdmin.ResolveShopDefinition(npc.ShopId);
            if (shop is null)
            {
                return new InventoryActionResult(false, "Shop missing.", BuildInventorySnapshotLocked(player));
            }

            EnsureShopStockLocked(shop);
            var inv = InventoryForLocked(player);
            var ok = ShopRules.TrySell(
                shop,
                itemDefinitionId,
                quantity,
                _shopStock[shop.Id],
                (id, qty) => inv.TrySpend(id, qty).Success,
                (id, qty) => inv.TryDeposit(id, qty, player.Character.X, player.Character.Y, player.Character.Z).Success,
                out var message);

            if (ok)
            {
                player.IsDirtyForPersistence = true;
            }

            return new InventoryActionResult(ok, message, BuildInventorySnapshotLocked(player));
        }
    }

    public IReadOnlyList<QuestLogEntrySnapshot> GetQuestLog(string connectionId)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return Array.Empty<QuestLogEntrySnapshot>();
            }

            InitializeStarterNpcsLocked();
            return QuestRules.BuildVisibleQuestLog(
                player.Character,
                templateId => _npcs.Values.FirstOrDefault(n =>
                    string.Equals(n.TemplateId, templateId, StringComparison.OrdinalIgnoreCase))?.Name);
        }
    }

    public float GetVandalismScoreForTests(Guid characterId)
    {
        lock (_simLock)
        {
            return GetVandalismScoreLocked(characterId);
        }
    }

    /// <summary>Test hook: place an NPC and optionally force combat aggro / large body flag.</summary>
    public bool TryConfigureNpcForTests(
        Guid npcId,
        float x,
        float y,
        float z,
        Guid? aggroCharacterId = null,
        bool? isLarge = null)
    {
        lock (_simLock)
        {
            if (!_npcs.TryGetValue(npcId, out var npc))
            {
                return false;
            }

            npc.X = x;
            npc.Y = y;
            npc.Z = z;
            npc.TargetX = x;
            npc.TargetY = y;
            npc.TargetZ = z;
            if (aggroCharacterId.HasValue)
            {
                npc.AggroCharacterId = aggroCharacterId.Value;
            }

            if (isLarge.HasValue)
            {
                npc.IsLarge = isLarge.Value;
            }

            return true;
        }
    }

    private void EnsureShopStockLocked(ShopDefinition shop)
    {
        if (_shopStock.ContainsKey(shop.Id))
        {
            return;
        }

        var stock = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in shop.Stock)
        {
            stock[line.ItemDefinitionId] = line.StockQuantity;
        }

        _shopStock[shop.Id] = stock;
    }

    private static bool IsWithinNpcReach(PlayerCharacter ch, NpcActor npc)
    {
        if (!string.Equals(ch.ZoneId, npc.ZoneId, StringComparison.OrdinalIgnoreCase) ||
            MathF.Abs(ch.Z - npc.Z) > 1.25f)
        {
            return false;
        }

        var dx = ch.X - npc.X;
        var dy = ch.Y - npc.Y;
        return dx * dx + dy * dy <= NpcInteractReach * NpcInteractReach;
    }
}
