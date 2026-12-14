# Cradle RPG — Technical Architecture (`docs/ARCHITECTURE.md`)

This document describes the runtime architecture, project dependencies, persistence strategy, SQL schema, network protocol, and frontend structure of **Cradle RPG**.

Chunk / Valley continuity deep dive: [CHUNK_WORLD.md](CHUNK_WORLD.md). Admin map APIs: [ADMIN_MAP.md](ADMIN_MAP.md). Mars LAN: [MARS_PLAYTEST.md](MARS_PLAYTEST.md). Net budgets: [NETWORKING_AND_NETLOGS.md](NETWORKING_AND_NETLOGS.md).

---

## 1. Solution & Dependency Graph

```text
Game.WebClient (TypeScript / HTML5 Canvas / CSS)
       │  (MSBuild compiles & copies to Game.Server/wwwroot/)
       ▼
Game.Server (ASP.NET Core + SignalR + GameLoop HostedService)
       ├──► Game.Core (Pure C# domain, rules, TickEngine, spatial math)
       └──► Game.Persistence (EF Core, SQL LocalDB, Write-Behind cache)
                   └──► Game.Core

Game.Database (Microsoft.Build.Sql -> Game.Database.dacpac)
  └── Mirrors SQL schema of Game.Persistence for DACPAC / SqlPackage deployments

Game.Tests (xUnit + WebApplicationFactory)
  └── Tests Game.Core, Game.Persistence, and Game.Server
```

- **`Game.Core`** has **zero** NuGet/framework dependencies on EF Core, ASP.NET Core, or SignalR.
- **`Game.Server`** sets `Cache-Control: no-cache, must-revalidate` on static files so mobile browsers immediately pick up updated JS/CSS builds.

---

## 2. Authoritative Server Simulation Loop

### `GameLoop` (`src/Game.Server/Services/GameLoop.cs`)
- Registered as a singleton `BackgroundService` that drives `TickEngine` using a `PeriodicTimer` (default **30 ticks/sec**, live-configurable via `/api/admin/settings/tick-rate` and persisted in `ServerConfigs` under `TickRatePerSecond`).
- On each tick:
  1. Calls `TickEngine.Step(deltaSeconds)`.
  2. Pushes tailored per-connection `WorldStateSnapshot` broadcasts over SignalR (`ReceiveWorldState`) to active in-world players.
  3. Drains dirty characters into `IPlayerRepository.MarkStateUpdated(...)` for background write-behind persistence.
  4. Periodically (~1s):
     - Persists dirty world containers (`InventoryContainer` moves/updates), damaged tiles, or sculpted terrain changes to SQL.
     - Broadcasts `ServerStatusSnapshot` (`ReceiveServerStatus`) with live tick count, TPS, DB connectivity, and online player count.

### `TickEngine` (`src/Game.Core/Simulation/TickEngine.cs` + `TickEngine.Inventory.cs`)
- Partial class holding all authoritative live world state behind an internal lock:
  - **Active sessions & characters** (`ActiveSession`, `PlayerCharacter`, `PlayerCore`, `PlayerTechnique`).
  - **`SpatialGrid`** (`src/Game.Core/Spatial/SpatialGrid.cs`): **global** chunk-based proximity queries (`ChunkCoord`) for nearby players, AoE effects, and snapshot scoping.
  - **`ChunkWorldLayer`** / **`ZonePlacementCatalog`**: places zone-local authored content onto a continuous global XY lattice (clan triangle + rest-of-Valley pads); **local polygons** (not only AABBs) for zone ownership so pads tessellate without interior overlap and interstitial gaps fill to nearest-pad midlines; silent edge membership; edge height bake for all `EdgeLink`s. **`SacredValleyMountainRingCatalog`** sculpts steep mountain rings (real impassable borders) with EdgeLink pass corridors. Phase-4 admin edits (origin/edge nudge, walkable paint) persist under `ServerConfigs` `ChunkWorld:*` via `ChunkWorldEditStore`; Valley Map draws polygon rings.
  - **`WorldMap`** (`src/Game.Core/Simulation/WorldMap.cs`) & **`TerrainHeightmap`** (`src/Game.Core/Spatial/TerrainHeightmap.cs`): 3D `(X, Y, Z)` tile collisions (SQL stays zone-local; compose-at-load global indexes for streaming), stair ramp elevation interpolation, tile durability/destruction, and continuous rolling hill terrain vertex heights + cratering.
  - **`VitalAuraField`** (`src/Game.Core/Spatial/VitalAuraField.cs`): spatial cells of depletable, regenerating ambient Vital Aura keyed by `(ZoneId, CellX, CellY, RelativeZ)`, fed by SQL `AuraSources` and dynamic `GroundItem` props.
  - **`CyclingCirculator`** (`src/Game.Core/Simulation/CyclingCirculator.cs`): server-side Paper Doll circulatory mini-game physics (orbit angle, radius, breath beat phase, pressure bar).
  - **`TechniqueWeaver`** & **`TechniquePathAnalyzer`** (`src/Game.Core/Simulation/`): arc-length resampling, path validation, `PersonalPathSignature` offsets, and weaving progress.
  - **`CombatRules`** (`src/Game.Core/Simulation/CombatRules.cs`): density-scaled skill damage, elemental weakness/resistance multipliers, KO/respawn timers.
  - **`InventoryRules`** (`src/Game.Core/Simulation/InventoryRules.cs`): multi-container access checks, bulk/weight/slot validation, Hands heavy-carry encumbrance, dynamic ground prop aura registration.
  - **`GameTuningOptions`** (`src/Game.Core/Simulation/GameTuningOptions.cs`): 22 live-editable SQL tuning parameters applied without server restart.

---

## 3. Persistence & Write-Behind Architecture

`Game.Persistence` (`src/Game.Persistence/`) separates **critical state mutations** from **high-frequency continuous state**:

1. **Memory-First Write-Behind Buffer (`WriteBehind/`):**
   - `CharacterWriteBehindBuffer` + `WriteBehindFlushWorker` (`Channel<T>`) coalesce frequent updates (movement coordinates, Madra/HP ticks, Channel Strain, cycling progress) in memory and batch-flush to SQL.
   - `PlayerCharacter.Version` is configured as an EF Core **optimistic concurrency token** (`IsConcurrencyToken()`) to prevent silent overwrites.
   - Immediate flushes (`FlushCharacterAsync` / `FlushAllAsync`) run on:
     - `EnterWorld` (when switching characters), `LeaveWorld`, and `OnDisconnectedAsync`.
     - Breakthroughs, Core Splits, Technique bind/delete, Admin cultivation edits, and graceful server shutdown (`ApplicationStopping`).
2. **Immediate SQL Persistence:**
   - Account/Character CRUD, unique-name enforcement (`DuplicateNameException` -> HTTP `409 Conflict`).
   - Inventory transfers, item uses, equips, hitches, drops/places, pickups (`IInventoryRepository`).
   - World tile edits & terrain sculpting (`IWorldTileRepository`).
   - Aura sources (`IAuraSourceRepository`).
   - Live server settings, tuning knobs, and stateful tuning presets (`IServerConfigRepository`).

---

## 4. SQL Database Schema (`CradleRpgDb`)

Defined identically in `src/Game.Persistence/GameDbContext.cs` (EF Core migrations in `src/Game.Persistence/Migrations/`) and `src/Game.Database/dbo/Tables/*.sql`:

| Table | Purpose | Key Indexes / Notes |
| --- | --- | --- |
| `dbo.Accounts` | Player & admin accounts (`IsAdmin`, `HighestStageReached`) | Unique index on `DisplayName`. Seeded `TestAdmin` account. |
| `dbo.Characters` | Character identity, `(X, Y, Z)`, `Stage`, `Health`, `ChannelStrain`, `PersonalPathSignature`, cultivation stats, active core mirrors | Unique index on `Name`; `Version` concurrency token; FK -> `Accounts` (Cascade). |
| `dbo.PlayerCores` | Per-core state (`CoreIndex`, `Madra`, `MadraMax`, `CoreDensity`, `AspectCompositionJson`, `ActiveCyclingTechnique`, `TargetAspectRatioJson`, `PassiveRegenRate`, swing stats) | Unique index on `(CharacterId, CoreIndex)`; FK -> `Characters` (Cascade). |
| `dbo.PlayerTechniques` | Crafted/bound Sacred Arts skills (`TechniqueType`, `Aspect`, `EnforcerTarget`, `ForgerShape`, `PathPointsJson`, `CoreId`, `SlotIndex`) | Index on `(CharacterId, CoreId, SlotIndex)`; FK -> `Characters` (Cascade). |
| `dbo.WorldTiles` | Persistent 3D structures (`ZoneId`, `TileX`, `TileY`, `Z` snapped to 0.25, `TileType`, `Health`, `MaxHealth`) | Unique index on `(ZoneId, TileX, TileY, Z)`. |
| `dbo.TerrainVertices` | Sculpted rolling hills & blast craters (`ZoneId`, `VertexX`, `VertexY`, `Height`, `Health`, `MaxHealth`) | Unique index on `(ZoneId, VertexX, VertexY)`. |
| `dbo.AuraSources` | Persistent Vital Aura emitters (`ZoneId`, `X`, `Y`, `Z`, `Aspect`, `SecondaryAspect`, `PeakDensity`, `PeakAmount`, `Radius`, `RegenPerSecond`) | Index on `(ZoneId, IsActive)`. Seeded once (guarded by `StarterAuraSourcesSeeded`). |
| `dbo.ServerConfigs` | Key-value config store (`TickRatePerSecond`, `Tuning:*`, `TuningPreset:*`, `TuningPreset:ActiveId`, one-time seed flags) | PK on `Key`. |
| `dbo.ItemDefinitions` | SQL item catalog (`Id`, `Name`, `Category`, `SizeCategory`, `Bulk`, `Weight`, `MaxStack`, `HealHealth`, `RestoreMadra`, `EmittedAuraAspect`, `EmittedAuraStrength`, `IconGlyph`, `ColorHex`, `ActionsJson`, `EquipSlot`) | PK on string `Id`. `ActionsJson` holds weapon/tool action specs; `EquipSlot` marks Paper Doll gear. |
| `dbo.InventoryContainers` | Personal (`Hands`, `Pockets`, `Backpack`, `Soulspace`) & World (`WorldChest`, `Cart`, `PackAnimal`, `GroundItem`) storage containers | Indexes on `OwnerCharacterId` and `(ZoneId, ContainerType)`. |
| `dbo.InventoryItems` | Item stacks inside containers (`ContainerId`, `ItemDefinitionId`, `Quantity`, `SlotIndex`) | FK -> `InventoryContainers` (Cascade), `ItemDefinitions` (NoAction). |

Also in `Game.Database`:
- View: `dbo.vw_AccountCharacterSummary`
- Stored Procedure: `dbo.usp_GetAccountRoster`
- Post-Deployment Script: `Scripts/PostDeployment/Script.PostDeployment.sql`
- Publish Profile: `Publish/LocalDB.publish.xml`

---

## 5. Network Protocol Reference

### REST API (`src/Game.Server/Program.cs`)

**Player & Auth (no passwords yet — display-name sign-in):**
- `POST /api/auth/login` — Sign in by `DisplayName`.
- `POST /api/auth/register` — Create non-admin account (409 on duplicate).
- `GET /api/auth/accounts/{accountId}` — Fetch single account.
- `GET /api/accounts/{accountId}/characters` — List characters for an account.
- `POST /api/characters` — Create character (409 on duplicate).
- `DELETE /api/characters/{characterId}` — Delete character & evict live sessions.

**Admin Console (`/admin` -> `/api/admin/*`, gated by `X-Account-Id` header verifying `Account.IsAdmin` in SQL):**
*(Note: single endpoint filter in `Program.cs` designed to be swapped to JWT/`RequireAuthorization` when passwords land.)*
- Accounts & Sessions: `GET/POST /accounts`, `PUT /accounts/{id}/admin`, `DELETE /accounts/{id}`, `GET /accounts/{id}/characters`, `GET /sessions`.
- Characters: `DELETE /characters/{id}`, `PUT /characters/{id}/cultivation`, `POST /characters/{id}/grant-item`.
- Settings & Live Tuning: `GET /settings`, `PUT /settings/tick-rate`, `GET/PUT /tuning`, `POST /tuning/presets`, `POST /tuning/presets/{id}/activate`, `POST /tuning/presets/{id}/reset`, `DELETE /tuning/presets/{id}`.
- Aura & World Storage: `GET /aura/sources`, `POST /aura/spawn`, `DELETE /aura/sources/{id}`, `GET /items`, `GET/POST /world-containers`, `DELETE /world-containers/{id}`.
- Chunk world / Valley Map: `GET /chunk-world`, `PUT /chunk-world/placements/{zoneId}`, `PUT /chunk-world/edges/{label}`, `POST /chunk-world/edges/{label}/walkable`, `GET /chunk-world/bake-preview`, `POST /chunk-world/bake`, `POST /chunk-world/teleport-to-edge`, `POST /chunk-world/reset` — see [ADMIN_MAP.md](ADMIN_MAP.md) / [CHUNK_WORLD.md](CHUNK_WORLD.md).
- Client net dumps: `GET /net-logs`, `GET /net-logs/{fileName}` — files under `{ContentRoot}/logs/net-client/` (see [NETWORKING_AND_NETLOGS.md](NETWORKING_AND_NETLOGS.md)).

### SignalR Hub (`/gamehub` — `src/Game.Server/Hubs/GameHub.cs`)

**Server -> Client Events:**
- `ReceiveServerStatus` (`ServerStatusSnapshot`) — TPS, tick count, DB health, online count.
- `ReceiveWorldState` (`WorldStateSnapshot`) — Player state, cores, techniques, nearby players, visible 3D tiles (full **TileStream** slices or dirty patches), terrain vertices, Vital Aura cells (when Copper Sight is active), active skill VFX, floating combat damage numbers, nearby world containers & ground items. Per-connection High/Mid/Low budgets gate send Hz and tiles/message — see [NETWORKING_AND_NETLOGS.md](NETWORKING_AND_NETLOGS.md).

**Client -> Server Hub Methods:**
- **Session & Health:** `EnterWorld(characterId)`, `LeaveWorld()`, `Ping(clientSentMs)`, `SetNetQuality(quality)`, `UploadNetLog(dump, netQuality?)`.
- **Movement & Core Mode:** `SendInput(moveX, moveY)`, `SetCoreAction(action)`, `TriggerBreakthrough()`.
- **Paper Doll Cycling:** `SendCyclingControl(pressure, flowDirection, radialDir)`, `ToggleCyclingDirection()`, `TriggerBreathPulse()`, `StopManualCycling()`.
- **Cores & Cycling Config:** `SelectCore(coreId)`, `SplitCore()`, `SetCyclingTechnique(techniqueId, targetPurifyAspect?)`, `SetCoreTargetRatio(targetMix?)`.
- **Technique Weaving & Casting:** `SetPaperDollMode(techniqueMode)`, `SetTechniquePath(points, customName?)`, `ClearTechniquePath()`, `GetTechniqueBlueprints()`, `DeleteTechnique(techniqueId)`, `CastTechnique(techniqueId)`, `CastStriker()`.
- **Multi-Container Inventory & Props:** `GetInventory()`, `TransferInventoryItem(src, item, dest, qty)`, `UseInventoryItem(container, item)`, `UseItemAction(container, item, actionId)` (equipped gear only), `EquipItem(sourceContainer, item)`, `UnequipItem(item, preferredDest?)`, `ToggleContainerEquip(container)`, `ToggleContainerFollow(container)`, `DropInventoryItem(src, item, qty)`, `PickupWorldItem(groundContainerId, preferredDest?)`.
- **Admin In-World Tools (verified `Account.IsAdmin`):** `SetWorldTile(x, y, z, tileType)`, `SculptTerrain(vx, vy, mode, targetZ)`.

---

## 6. WebClient Architecture (`src/Game.WebClient/`)

Compiled by `Microsoft.TypeScript.MSBuild` (`tsconfig.json`) into `src/Game.Server/wwwroot/js/`:

| File | Responsibility |
| --- | --- |
| `index.html` & `styles.css` | Player client shell (Login -> Character Select -> Live 2.5D World HUD, touch joystick, mobile `100dvh` modals). |
| `admin.html` & `src/admin.ts` | `/admin` server console (tick rate, SQL tuning + presets, aura spawn, world tools; links to players/NPCs/map pages). |
| `admin-players.html` & `src/admin-players.ts` | `/admin/players` — accounts, admin flags, characters, live sessions, cultivation/item grants (split from `/admin`). |
| `admin-npcs.html` & `src/admin-npcs.ts` | `/admin/npcs` — NPC/monster templates, shops, guard threshold, world time, schedules (split from `/admin`). |
| `admin-map.html` & `src/admin-map.ts` | `/admin/map` — Valley Map: polygon placements, EdgeLinks, Phase-4 nudge/walkable/bake/teleport (see [ADMIN_MAP.md](ADMIN_MAP.md)). |
| `src/app.ts` | Main client coordinator: SignalR lifecycle + reconnect auto-rejoin, ping/jitter network health monitor, HUD bindings, keyboard/touch controls, inspect card, admin build/sculpt toolbar. |
| `src/worldCanvas.ts` | 2.5D HTML5 Canvas renderer: continuous terrain heightmap shading, 3D `(X, Y, Z)` depth-sorted walls/floors/stairs/railings, roof/overhang ghosting so doors & lower levels stay readable, Copper Sight Vital Aura overlays, skill VFX & damage popups, 2.5D world containers & custom ground prop art. |
| `src/characterWindow.ts` | Interactive Character "Paper Doll" modal: core switcher, Split Core, circulatory cycling mini-game (pressure bar, breath beat ring, orbit visual), and Sacred Arts technique path drawing/weaving UI. |
| `src/inventoryWindow.ts` | Multi-container Inventory UI: mobile swipeable container tabs, availability badges, weight/slot meters, item Use/Equip/Unequip/Transfer/Place/Drop/Pick Up, Backpack equip/set-down, Cart/Pack Mule follow/park. |
| `src/equipmentPanel.ts` | Paper Doll equipment slots on the Character page: shows equipped gear per slot and a picker to equip, swap, or unequip. |
| `src/terrainHeightmap.ts` | Client-side bilinear terrain height sampling mirroring `Game.Core.Spatial.TerrainHeightmap`. |
| `src/api.ts` & `src/models.ts` | Typed REST client and TypeScript DTO interfaces mirroring C# contracts/snapshots. |
