---
description: Root AI agent guide for Cradle RPG — architecture, hard invariants, build/test commands, and links to deep-dive documentation.
---

# Cradle RPG — AI Agent Guide (`AGENTS.md`)

This repository contains **Cradle RPG**, a persistent multiplayer 2.5D/3D action-cultivation RPG inspired by Will Wight's *Cradle* series (Sacred Arts, Madra cores, Vital Aura, cycling, technique weaving, destructible terrain, and spatial inventory).

## Read This First — Documentation Map

Keep this file concise; consult the deep-dive docs in `docs/` when working on a specific area:

- **[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)** — Solution dependency graph, simulation loop (`GameLoop` / `TickEngine`), write-behind persistence, all 11 SQL tables, REST + SignalR `/gamehub` API surface, and TypeScript WebClient layout.
- **[docs/GAME_SYSTEMS.md](docs/GAME_SYSTEMS.md)** — Complete game-design rules for Cultivation/Cores, Vital Aura, Paper Doll Cycling & Technique Weaving, 3D World & Rolling Terrain, Combat/Tuning Presets, and Multi-Container Inventory + Ground Props.
- **[docs/SACRED_ARTS_EFFECTS.md](docs/SACRED_ARTS_EFFECTS.md)** — TechniqueEffectCatalog, Life heal/Wither/overflow, WorldFields Burn/Puddle, hazard quench + self-damage, Flip path order, Condensed Stone, Phantom Hands / hauler mobility, `/admin` vs `/admin/players` vs `/admin/npcs`.
- **[docs/SACRED_VALLEY.md](docs/SACRED_VALLEY.md)** — Clans/schools, zone graph + Seven-Year Festival, day/night teachers, reputation / single primary affiliation, starts & danger gradient, `LearnFromNpc` discovery.
- **[docs/CHUNK_WORLD.md](docs/CHUNK_WORLD.md)** — Global chunk lattice, silent EdgeLinks, complex polygons, mountain rings, PRs #42–#49 travel history (soft seams superseded).
- **[docs/ADMIN_MAP.md](docs/ADMIN_MAP.md)** — `/admin/map` Valley Map + `ChunkWorld:*` nudge / walkable / bake / teleport APIs.
- **[docs/MARS_PLAYTEST.md](docs/MARS_PLAYTEST.md)** — Mars LAN Debug playtest: bind `0.0.0.0:5150`, restart recipe, post-#42–#49 checks.
- **[docs/MADRA_DENSITY.md](docs/MADRA_DENSITY.md)** — Effective pool = density×madra; cast cost / duration / range stage scaling; large Ruler Copper density gate.
- **[docs/RUNE_SOULSMITH_COMPANIONS.md](docs/RUNE_SOULSMITH_COMPANIONS.md)** — Flat Runes (U) glyphs + discovery, soulsmith forms/gems/linking, prosthetics, construct pets, selective sacred-beast taming.
- **[docs/ITEMS_AND_SKILLS.md](docs/ITEMS_AND_SKILLS.md)** — How to extend items (`ActionsJson`), trade skills (`SkillCatalog` / `SkillActionKinds`), labor timers, loot/build tables, and admin `SkillTune:*` overrides.
- **[docs/INVENTORY_ACCESS.md](docs/INVENTORY_ACCESS.md)** — Generic `IInventoryAccess` façade (`Count` / `Has` / `FindStack` / `TrySpend` / `TryDeposit`) for gameplay systems — prefer this over hand-rolling bag/cart/ground reach logic.
- **[docs/NETWORKING_AND_NETLOGS.md](docs/NETWORKING_AND_NETLOGS.md)** — World-state send Hz, TileStream, dirty patches, High/Mid/Low net budgets, client Log dumps (`logs/net-client/`), and how to read Ping/FAT/stream-busy captures.
- **[docs/ROADMAP.md](docs/ROADMAP.md)** — Completed milestones, known quirks/placeholders, and planned upcoming systems.

---

## Solution Structure & Hard Architectural Boundaries

Always use **`CradleRpg.sln`**.

| Project | Path | Role & Strict Boundary |
| --- | --- | --- |
| **Game.Core** | `src/Game.Core` | Pure .NET 10 domain models, repository interfaces, rules, spatial math, and `TickEngine`. **MUST have zero references to EF Core, ASP.NET Core, SignalR, or global static mutable state.** |
| **Game.Persistence** | `src/Game.Persistence` | EF Core `GameDbContext` (SQL Server LocalDB `CradleRpgDb`), migrations, synchronous repositories, and memory-first write-behind cache (`CharacterWriteBehindBuffer` + `WriteBehindFlushWorker` with `Version` optimistic concurrency). |
| **Game.Database** | `src/Game.Database` | SDK-style SQL Server Database Project (`Microsoft.Build.Sql`) compiling to `Game.Database.dacpac` (tables, views, stored procedures, publish profile, post-deployment seed). |
| **Game.Server** | `src/Game.Server` | ASP.NET Core host, `GameLoop` (`BackgroundService`), SignalR `GameHub` (`/gamehub`), player REST endpoints (`/api/auth/*`, `/api/characters/*`), and admin-gated endpoints (`/api/admin/*`). |
| **Game.WebClient** | `src/Game.WebClient` | TypeScript + HTML5 Canvas + CSS client (`index.html` player client, `admin.html` `/admin` console). Automatically compiled by MSBuild into `src/Game.Server/wwwroot/`. |
| **Game.Tests** | `tests/Game.Tests` | xUnit unit, persistence, and `WebApplicationFactory` integration test suite. |

---

## Golden Rules (Non-Negotiable Project Invariants)

1. **Edit `src/Game.WebClient/`, NEVER `src/Game.Server/wwwroot/`:**
   - `src/Game.Server/wwwroot/` is a build output populated automatically from `src/Game.WebClient/` via `Microsoft.TypeScript.MSBuild` and MSBuild copy targets. Edits to `wwwroot/` will be overwritten on the next build.
2. **Keep `Game.Core` pure & deterministic:**
   - All gameplay logic belongs in `Game.Core` (`TickEngine`, `CombatRules`, `InventoryRules`, `WorldMap`, `VitalAuraField`, `CyclingCirculator`, `TechniqueWeaver`) so it runs deterministically in `Game.Tests` without SQL or HTTP.
   - `TickEngine` is thread-safe via its internal lock; never mutate live `PlayerCharacter`, `PlayerCore`, or `InventoryContainer` instances outside `TickEngine` lock methods.
3. **No hardcoded world/balance data — persist everything in SQL:**
   - World geometry (`WorldTiles`), sculpted terrain (`TerrainVertices`), ambient Vital Aura (`AuraSources`), item definitions (`ItemDefinitions`), world storage & dropped props (`InventoryContainers` + `InventoryItems`), tick rate, live tuning knobs (`Tuning:*`), and stateful tuning presets (`TuningPreset:*`) all live in SQL.
   - Code-side `BuildStarter*` builders exist **only** to seed a brand-new database once (guarded by `ServerConfigs` flags like `StarterAuraSourcesSeeded` / `StarterWorldContainersSeeded`). Once seeded, SQL is 100% authoritative.
4. **Keep EF Core migrations and `Game.Database` SQL project in sync:**
   - Whenever you add/modify tables, columns, or indexes in `GameDbContext` + `src/Game.Persistence/Migrations/`, **also** update the corresponding `.sql` files in `src/Game.Database/dbo/Tables/` and verify `Game.Database.sqlproj` builds cleanly with 0 warnings/errors.
5. **Respect Sacred Arts lore & simulation invariants:**
   - **No Pure Vital Aura in the world:** `Pure` Madra is only generated internally by a core's passive regen; never spawn or allow `Pure` world aura sources (`AuraAspects.IsValidWorldAura`).
   - **Single continuous `CoreDensity` scale:** Density never resets to 0 on stage breakthrough (`Foundation 0–100`, `Copper 100–200`, `Iron 200–300`, `Jade 300–400`, `Gold 400–500`). Comparisons (aura density, combat damage, affinity shift resistance) derive directly from `CoreDensity`.
   - **Per-core ownership:** Players can split cores (Foundation/Copper, 40/40 MadraMax split, density preserved). Cycling technique, aspect mix, passive regen, target ratio, and bound techniques belong to individual `PlayerCore` rows, not globally to the character.
   - **Soulspace privacy:** `Soulspace` containers are strictly private (`IsPrivate = true`, `IsStealable = false`) and must never be exposed to other players or world snapshots.
6. **Mobile-first UI design & dark viewport hygiene:**
   - The owner actively tests on a **phone over LAN** (`http://mars:5150` / `http://192.168.3.33:5150`).
   - Every HUD panel, modal, canvas control, and `/admin` view must work cleanly on narrow touch screens without overflowing containers, clipped buttons, or awkward scrolling. Use touch-friendly controls, `100dvh` / `100%` sheets, and `step="any"` on decimal inputs.
   - Keep `html { height: 100%; background-color: var(--bg); }`, `:root { color-scheme: dark; }`, `body.in-world { height: 100vh; height: 100dvh; overflow: hidden; }` in `src/Game.WebClient/styles.css`, and `viewport-fit=cover` + `<meta name="theme-color" content="#0f1419" />` in `src/Game.WebClient/index.html` — omitting `html` background or viewport lock causes a **white bar at the bottom** on mobile browsers.
7. **Git discipline:**
   - Do **not** run `git commit` unless the user explicitly asks to commit.
   - There is **no git remote** configured — never attempt `git push`.

---

## Common Commands & Environment Notes

- **Build & run all tests (also compiles TypeScript and `Game.Database.dacpac`):**
  ```powershell
  dotnet test CradleRpg.sln
  ```
- **Run the server for local + phone LAN testing (IMPORTANT — NEVER bind to `localhost` only):**
  ```powershell
  dotnet run --project src/Game.Server/Game.Server.csproj --no-launch-profile --urls http://0.0.0.0:5150
  ```
  - **Do NOT use `--urls http://localhost:5150`**: binding only to `localhost` blocks testing from phones and other LAN devices. Always bind to `0.0.0.0:5150` and pass `--no-launch-profile` so `launchSettings.json` doesn't override the URL.
  - **Updating UI/CSS while running:** edit files in `src/Game.WebClient/` and run `dotnet build src/Game.WebClient/Game.WebClient.csproj --no-restore` to sync `src/Game.Server/wwwroot/` without restarting the server.
  - Player client: `http://mars:5150` or `http://192.168.3.33:5150` (local: `http://localhost:5150`)
  - Admin Console: `http://mars:5150/admin` (tuning / world tools); Accounts & Players: `http://mars:5150/admin/players`; NPCs & Monsters: `http://mars:5150/admin/npcs` (seeded SQL admin: **`TestAdmin`**, no password yet)
- **Database:**
  - Local dev uses SQL Server LocalDB: `(localdb)\mssqllocaldb`, database `CradleRpgDb`.
  - Migrations auto-apply on startup when `Database:AutoMigrateOnStartup` is `true` (`appsettings.json`).
  - Set `Database__AutoMigrateOnStartup=false` in staging/production when deploying schema via `Game.Database.dacpac`.
- **Adding a new feature checklist:**
  1. Model & deterministic rules in `src/Game.Core/`.
  2. Persistence in `src/Game.Persistence/` (EF mapping + migration) AND `src/Game.Database/dbo/Tables/` (SQL schema).
  3. Server wiring in `src/Game.Server/Program.cs`, `GameHub.cs`, and/or `GameLoop.cs`.
  4. UI & Canvas rendering in `src/Game.WebClient/` (remember responsive phone CSS!).
  5. Unit + integration tests in `tests/Game.Tests/` and run `dotnet test CradleRpg.sln`.
