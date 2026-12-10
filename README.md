# Cradle RPG — Build 1 ("Lobby & Heartbeat" Vertical Slice)

Decoupled persistent multiplayer RPG vertical slice built with **.NET 10 (C#)**, **EF Core (SQL Server LocalDB)**, **ASP.NET Core + SignalR**, **TypeScript**, and **xUnit**.

## Solution Structure

| Project | Path | Responsibility |
| --- | --- | --- |
| **Game.Core** | `src/Game.Core` | Pure C# domain models (`Account`, `PlayerCharacter`, `ServerConfig`), repository contracts, and `TickEngine` (`PeriodicTimer` + active session tracking). Zero EF Core or ASP.NET references. |
| **Game.Persistence** | `src/Game.Persistence` | EF Core `GameDbContext` for SQL Server LocalDB, initial migration, synchronous account/character creation, and memory-first write-behind cache + `Channel<T>` flush worker with optimistic concurrency on `Version`. |
| **Game.Server** | `src/Game.Server` | ASP.NET Core host, auto-migrations on startup, `GameLoop` (`BackgroundService`) broadcasting 1-second `ServerStatusSnapshot` heartbeats, minimal REST endpoints (`/api/accounts`, `/api/characters`), and SignalR `GameHub` (`/gamehub`). |
| **Game.WebClient** | `src/Game.WebClient` | Clean TypeScript + HTML/CSS 3-panel Lobby & Heartbeat dashboard. Compiled automatically on build via `Microsoft.TypeScript.MSBuild` into `src/Game.Server/wwwroot/`. |
| **Game.Tests** | `tests/Game.Tests` | Fast xUnit smoke & regression suite for Visual Studio Test Explorer covering `TickEngine`, `Game.Persistence` write-behind flushing, and `WebApplicationFactory` API integration. |

## Quick Start (Visual Studio 2022+)

1. Open `CradleRpg.sln` in Visual Studio.
2. Set **`Game.Server`** as the Startup Project.
3. Press **F5**:
   - `Game.WebClient` compiles TypeScript (`src/*.ts`) into `src/Game.Server/wwwroot/js/` and copies `index.html` + `styles.css`.
   - `Game.Server` automatically applies the `InitialCreate` EF Core migration to `(localdb)\mssqllocaldb` (`CradleRpgDb`).
   - Your browser opens the 3-panel Lobby & Heartbeat dashboard connected to `/gamehub`.
4. Open **Test Explorer** (`Test -> Test Explorer`) and click **Run All** to execute `Game.Tests`.

## Inspecting LocalDB in Visual Studio

`View -> SQL Server Object Explorer -> (localdb)\mssqllocaldb -> Databases -> CradleRpgDb -> Tables`
