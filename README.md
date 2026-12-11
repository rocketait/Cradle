# Cradle RPG

A persistent multiplayer 2.5D/3D cultivation RPG inspired by *Cradle*, built with **.NET 10 (C#)**, **EF Core + SQL Server LocalDB**, **Microsoft.Build.Sql (`DACPAC`)**, **ASP.NET Core + SignalR**, **TypeScript + HTML5 Canvas**, and **xUnit**.

> **AI Assistants & Contributors:** Start with **[AGENTS.md](AGENTS.md)** for architectural boundaries, invariants, and conventions, then see **[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)**, **[docs/GAME_SYSTEMS.md](docs/GAME_SYSTEMS.md)**, and **[docs/ROADMAP.md](docs/ROADMAP.md)**.

## Core Features

- **Sacred Arts Cultivation & Multi-Core System:** Continuous `CoreDensity` progression (Foundation -> Copper -> Iron -> Jade -> Gold), Madra fullness/overcharge/negative deficit, Channel Strain & Channel Burn, multi-core splitting (40/40), mixed aspect cores with Path Goals, and 7 cycling techniques.
- **Paper Doll Cycling & Technique Weaving:** Interactive circulatory cycling mini-game (Pressure, Breath beat, Rotate, Expand/Contract) plus freehand path crafting for Striker, Enforcer, Forger, and Ruler techniques bound per core.
- **3D `(X, Y, Z)` World & Rolling Terrain:** Multi-elevation walls, floors, railings, directional stairs, continuous sculpted terrain heightmap, relative-Z Vital Aura with toggleable Copper Sight, roof/overhang ghosting, and live in-world Admin Build/Sculpt & Inspect tools.
- **Density-Scaled Combat & Live SQL Tuning:** Health on players, structures, and terrain (with blast cratering), elemental weaknesses, and 22 SQL-backed live tuning knobs with stateful saved presets in `/admin`.
- **Multi-Container Inventory & Dynamic Item Aura:** Role-specific storage (`Hands`, `Pockets`, `Backpack`, `Soulspace`, `WorldChest`, `Cart`, `PackAnimal`, `GroundItem`), item Drop/Place/Pick Up, 2.5D world props, and dynamic Vital Aura emitted by placed relics/items.
- **Mobile-Ready Client:** Responsive phone UI, touch joystick, swipeable inventory tabs, and live network ping/jitter health indicator.

## Solution Structure (`CradleRpg.sln`)

| Project | Path | Responsibility |
| --- | --- | --- |
| **Game.Core** | `src/Game.Core` | Pure C# domain models, rules, spatial math, and authoritative `TickEngine`. Zero EF Core or ASP.NET references. |
| **Game.Persistence** | `src/Game.Persistence` | EF Core `GameDbContext` (SQL Server LocalDB `CradleRpgDb`), migrations, synchronous repositories, and memory-first write-behind flush worker (`Version` optimistic concurrency). |
| **Game.Database** | `src/Game.Database` | SDK-style SQL Server Database Project (`Microsoft.Build.Sql`) storing tables, views, stored procedures, post-deployment seeds, and LocalDB publish profile; compiles to `Game.Database.dacpac`. |
| **Game.Server** | `src/Game.Server` | ASP.NET Core host, `GameLoop` (`BackgroundService`), player/admin REST APIs, and SignalR `GameHub` (`/gamehub`). |
| **Game.WebClient** | `src/Game.WebClient` | TypeScript + HTML5 Canvas + CSS player client (`/`) and Admin Console (`/admin`). Compiled automatically on build into `src/Game.Server/wwwroot/`. |
| **Game.Tests** | `tests/Game.Tests` | xUnit unit, persistence, and `WebApplicationFactory` integration tests. |

## Quick Start

### Visual Studio 2022+
1. Open `CradleRpg.sln` and set **`Game.Server`** as the Startup Project.
2. Press **F5** — MSBuild compiles TypeScript into `src/Game.Server/wwwroot/`, applies pending EF Core migrations to `(localdb)\mssqllocaldb` (`CradleRpgDb`), seeds `TestAdmin` + starter world data once, and launches the server.
3. Run tests via **Test Explorer** (`Test -> Test Explorer -> Run All`).

### CLI / LAN Testing (Phone + PC)
```powershell
# Build & run all tests (also builds TypeScript and Game.Database.dacpac)
dotnet test CradleRpg.sln

# Start server reachable on LAN (e.g. http://mars:5150 or http://192.168.3.33:5150)
dotnet run --project src/Game.Server/Game.Server.csproj --no-launch-profile --urls http://0.0.0.0:5150
```
- **Player Client:** `http://localhost:5150` (or `http://mars:5150` on LAN)
- **Admin Console:** `http://localhost:5150/admin` (sign in with seeded admin account **`TestAdmin`**)

## Inspecting LocalDB & Deploying `Game.Database` (DACPAC)

- **Visual Studio LocalDB Explorer:** `View -> SQL Server Object Explorer -> (localdb)\mssqllocaldb -> Databases -> CradleRpgDb -> Tables`
- **DACPAC Publish:** Right-click **`Game.Database`** -> **Publish...** -> load `Publish/LocalDB.publish.xml`.
- **Staging / Production:** Set `"Database": { "AutoMigrateOnStartup": false }` in `appsettings.Production.json` (or env var `Database__AutoMigrateOnStartup=false`) so schema deployments are managed exclusively via `Game.Database.dacpac` / `SqlPackage`.
