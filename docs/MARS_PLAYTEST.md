# Cradle RPG — Mars Debug Playtest (`docs/MARS_PLAYTEST.md`)

How to run / restart the LAN playtest host **Mars** for phone + PC clients. Prefer **Debug** builds when Windows Firewall inbound rules only Allow Debug.

Related prefs: climb-first pacing; **dense Wei net first** (dirty patches, prediction+collision, small hot packets) before growing village density further.

---

## 1. Host & URLs

| Item | Value |
| --- | --- |
| Host | `mars` (LAN) / `192.168.3.33` |
| Bind | **`http://0.0.0.0:5150`** — never `localhost`-only |
| Player | `http://mars:5150` · `http://192.168.3.33:5150` · `http://localhost:5150` |
| Admin | `http://mars:5150/admin` |
| Valley Map | `http://mars:5150/admin/map` |
| Accounts / Players | `http://mars:5150/admin/players` |
| NPCs | `http://mars:5150/admin/npcs` |
| Admin account | **TestAdmin** (no password yet; use account GUID as `X-Account-Id`) |
| Typical repo on Mars | `C:\Users\mtait\source\repos\RPG` |

Feature-branch playtests are OK (firewall can be worked around). Merging to `master` before playtest is **optional**.

---

## 2. Restart recipe (Debug)

Run on the Mars machine (PowerShell / terminal in the repo):

```powershell
# 1) Stop prior Game.Server (free port 5150)
#    Find PID listening on 5150 and stop that process / prior `dotnet run`.

# 2) Update
git fetch origin
git checkout master
git pull --ff-only origin master

# 3) Build Debug (TypeScript → wwwroot included)
dotnet build CradleRpg.sln -c Debug

# 4) Start — MUST bind 0.0.0.0 and skip launch profile
dotnet run --project src/Game.Server/Game.Server.csproj --no-launch-profile --no-build -c Debug --urls http://0.0.0.0:5150
```

Smoke:

```text
GET http://127.0.0.1:5150/          → 200
GET http://127.0.0.1:5150/admin/map → 200
GET http://192.168.3.33:5150/      → 200
```

**Do not** wipe characters unless a migration note says so. Chunk-world EnterWorld composes zone-local → global once; leave world so SQL persists global XY.

UI-only edits while server runs: change `src/Game.WebClient/`, then `dotnet build src/Game.WebClient/Game.WebClient.csproj --no-restore` to sync `wwwroot/` without restart.

---

## 3. After Valley / chunk-world merges (#42–#49)

| Check | Expect |
| --- | --- |
| Walk Wei south road past `gy≈80` into Floor | Quiet `ZoneId` flip; **no** teleport / canvas wipe |
| Floor↔Li / Floor↔Kazan abutments | Same silent membership |
| Off-road at EdgeLink | Crossing allowed if walkable + height OK |
| Mountain rings | Impassable ridges; passes open at walkable EdgeLinks |
| `/admin/map` | Polygons tessellated; no deep interior overlap; gaps filled to midlines (#48/#49) |
| Phone Mid/Low in Wei | Idle mostly hot packets / dirty patches; no tip “second mouth” dumps |
| Floor↔Festival / Li↔Venture | Still **hub / graph** stubs — not physical silent edges |

Net diagnostics: HUD **Log** + **Net** quality → dumps under `{ContentRoot}/logs/net-client/` — see [NETWORKING_AND_NETLOGS.md](NETWORKING_AND_NETLOGS.md).

---

## 4. Common failure modes

| Symptom | Fix |
| --- | --- |
| Phone cannot connect | Server bound to localhost — restart with `0.0.0.0:5150` + `--no-launch-profile` |
| Firewall blocks inbound | Prefer **Debug** build; ensure Allow rule covers that binary |
| Stale JS/CSS on phone | Hard refresh; confirm WebClient build copied to `wwwroot/` |
| White bar / overflow on phone | Check `styles.css` `html` background + `body.in-world` `100dvh` (AGENTS.md rule 6) |
| Zone feel warps again | Soft-seam / tip remap must not be reintroduced — see [CHUNK_WORLD.md](CHUNK_WORLD.md) |

---

## 5. Latest deploy note (as of handoff)

Project store `internal/mars-restart-49.md`: after merge **#49** (`05a2a94`), Mars Debug rebuild listened on `0.0.0.0:5150`; characters **not** wiped. Treat that note as the last confirmed Mars tip unless a newer `internal/mars-restart-*.md` exists.
