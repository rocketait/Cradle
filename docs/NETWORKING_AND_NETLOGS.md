# Cradle RPG — Networking & Net Logs (`docs/NETWORKING_AND_NETLOGS.md`)

Guide for AIs and developers diagnosing world-state bandwidth, phone freezes, Ping spikes, and client net dumps. Grounded in **master** through dirty tile patches (**PR #28**, `e578316`), the net-quality / TileStream / net-log stack (**PRs #20–#27**), and the **chunk world** global neighborhood stream (**PRs #44–#49** — soft tip remaps from #43 removed).

Primary code:

| Area | Path |
| --- | --- |
| Budgets | `src/Game.Core/Models/ClientNetQuality.cs` |
| Snapshot / stream / patches | `src/Game.Core/Simulation/TickEngine.cs` (`BuildWorldStateSnapshotLocked`, `BuildTileDripSnapshotLocked`, `QueueTileUpsertLocked`) |
| Hub | `src/Game.Server/Hubs/GameHub.cs` (`SetNetQuality`, `UploadNetLog`, `Ping`) |
| Persist dumps | `src/Game.Server/Services/ClientNetLogStore.cs` |
| Admin fetch | `GET /api/admin/net-logs` in `src/Game.Server/Program.cs` |
| Client apply | `src/Game.WebClient/src/worldCanvas.ts` (`applyWorldTilePayload`) |
| Client diagnostics | `src/Game.WebClient/src/netLog.ts`, HUD wiring in `src/Game.WebClient/src/app.ts` |

---

## 1. Problem history (why this stack exists)

Wei clan plaza is dense (~1100 visible tiles). Early phone playtests on LAN showed freezes that looked like “packet drop” but were often **parse/apply stalls** plus SignalR queue pressure behind Ping.

| Stage | PR / commit family | Behavior | Approx cost / symptom |
| --- | --- | --- | --- |
| Pre-fix | — | Full tile arrays every ~20 Hz | ~16 Mbps; constant stalls |
| Cadence + omit | **#20** | Active/idle send stride; omit unchanged NPCs | ~8 KB hot packets @ 10/5 Hz; tiles still ~90 KB every ~2 s → freeze on refresh |
| Chunked TileStream | **#21** | Cap tiles per SignalR message | No giant frame; tiles could **vanish mid-refresh** if client cleared first |
| Day/night drip bug | **#22** | Tile-only drips omitted `WorldTimeOfDayHours` → client snapped to default night | Flickering night tint during streams |
| Keep-until-replace | **#23** | Upsert slices; prune only when generation completes | No wipe flicker |
| High/Mid/Low budgets | **#24** | Per-connection Hz, tiles/msg, drip cadence | Phone can drop quality when Ping spikes |
| Client Log HUD | **#25** | Ring-buffer console diagnostics | Live KB / apply ms / stream / ping |
| Upload on Log OFF | **#26** | `UploadNetLog` → `logs/net-client/` | Post-playtest dumps on server |
| Flora restream storms | **#27** | Passive flora **health** no longer bumps `_worldGeometryVersion`; passive restream backstop **30 s**; flush/upload net log on quality change | Mid/High stream-busy dropped; Low still saw residual full streams before patches |
| Dirty tile patches | **#28** (`e578316`) | Incremental edits enqueue tiny `WorldTiles` patches (no `TileStream`) | Dense Wei ≈ sparse for hot traffic; full stream only on structural triggers |

**Lesson:** Ping spikes ≠ client apply cost. Apply stayed ≤1 ms while 5–12 KB drip / restream storms still pushed RTT 20→90+. Prefer measuring with net logs over guessing.

---

## 2. Current architecture

### 2.1 World-state send path

`GameLoop` steps `TickEngine` (default **30 TPS**), then pushes a **per-connection** `WorldStateSnapshot` over SignalR `ReceiveWorldState`.

Per viewer each eligible tick:

1. Resolve **send stride** from idle/active + `ClientNetQuality` (`ResolveNetSendStride`).
2. Build snapshot (`BuildWorldStateSnapshotLocked`).
3. If a TileStream generation is draining and the drip interval allows, also/instead send **tile-only drips** (`BuildTileDripSnapshotLocked`) — empty entities, no SelfCore, but **always authentic `WorldTimeOfDayHours`** (PR #22).

Null semantics on the wire (client must preserve last value):

- `npcs: null` → unchanged; empty array clears.
- `worldTiles: null` → unchanged.
- `worldTiles` **array without** `tileStream` → **dirty patch** (upsert; `Empty` deletes cell).
- `tileStream` present → capped neighborhood stream slice.

### 2.2 Net quality budgets (`ClientNetQualityBudgets`)

Default preference: **Mid** (`localStorage.cradle_net_quality`, hub `SetNetQuality`). Server default for unknown connections is Mid.

| Preset | Active / Idle Hz | Max tiles / msg | Tile drip Hz (while streaming) |
| --- | --- | --- | --- |
| **High** | 10 / 5 | 48 | ~20 |
| **Mid** (default) | 8 / 4 | 32 | ~10 |
| **Low** | 5 / 2 | 20 | ~5 |

- Legacy constant `TickEngine.MaxWorldTilesPerMessage = 48` matches High; live sends use per-player budgets.
- HUD: `Net` select next to the ping pill; applied on enter/rejoin and on change.

### 2.3 TileStream (full neighborhood)

Used only when:

- Zone or chunk neighborhood changes
- Forced hub snapshot (`forceStaticGeometry`)
- ~**60 s** catch-up sync
- Structural `_worldGeometryVersion` bump **and** ≥ **`MinPassiveGeometryRestreamSeconds` (30)** since last static geometry send (map load, terrain sculpt, etc.)

**Chunk world layer (#44+):** TileStream neighborhoods are **global** 3×3 chunks (`GetTilesInGlobalNeighborhood` / delta). `ChunkCoord.ChunkSize=16`, `PerceptionChunkRadius=1`. Zone membership changes alone do **not** force a full replace — abutting neighbor tiles already stream. Soft tip remaps / ghost mouth prefetch (#43) are **removed**. Hub/admin `TravelToZone` still nulls geometry state and forces `Replace=true`. Wei phone budgets (`MaxTilesPerMessage` Mid/Low) unchanged — preference: **dense Wei net first** before packing more village density into the 3×3. Details: [CHUNK_WORLD.md](CHUNK_WORLD.md), Mars checks: [MARS_PLAYTEST.md](MARS_PLAYTEST.md).

Flow:

1. `BeginTileStreamLocked` queues all neighborhood tiles; first message may set `tileStream.replace=true`, `offset=0`.
2. Subsequent drips send ≤ `MaxTilesPerMessage` with rising `offset`, `replace=false`.
3. Client **upserts** immediately; **prunes unseen keys only when** `offset + count >= total` for that generation (`commitWorldTileGeneration`).

Do **not** clear the local tile array at generation start — that was the mid-refresh vanish bug.

### 2.4 Dirty tile patches (post #28)

Incremental mutations enqueue `_tilePatches` / `_tilePatchEpoch` instead of bumping `_worldGeometryVersion`:

- Flora heal/promote health
- Combat break/damage
- Plant / harvest / build / repair
- Admin paint (tile type changes that are not bulk structural)

Hot packets carry small `WorldTiles` arrays **without** `TileStream`. Client `applyWorldTilePatches`: upsert live tiles; `TileType == "Empty"` removes the cell.

`_worldGeometryVersion` remains for **structural** refreshes only (comments in `TickEngine`).

### 2.5 Other bandwidth mitigations already landed

- Unchanged NPC fingerprints → `npcs` omitted (`null`).
- **NPC hot deltas:** full `npcs` catalog only on presence change / first hot after TileStream / forced geometry. Same neighborhood → `npcDelta` + compact `npcMotions` (pose/vitals only) for NPCs whose quantized fingerprint moved (~0.25u / ~1 HP). Stops ~5KB full-list spikes when one walker moves.
- Passive geometry restream throttle (30 s floor).
- Client O(slice) upsert via key→index map (avoid `Array.from` rebuild of ~1100 tiles per drip).

---

## 3. Client Log diagnostics

### 3.1 Enable / disable

| Method | Detail |
| --- | --- |
| HUD | **Log** button next to Net quality (`Log` / `Log ON`) |
| localStorage | `cradle_net_log=1` (reload); only stores on/off — **not** the samples |
| Console | `window.cradleNetLog.enable()` / `.disable()` / `.toggle()` / `.dump()` / `.uploadNow()` / `.clear()` / `.help()` |

Ring buffer: last **120** world samples + **120** ping samples (`netLog.ts`).

### 3.2 Upload path

Uploads fire when:

1. Player turns **Log OFF** (reason `log-off`)
2. **Net quality changes** while samples exist (reason `quality-change`, tagged with **previous** quality, then ring cleared) — so High/Mid dumps are not rotated away before Log OFF
3. Manual `cradleNetLog.uploadNow()`

SignalR: `UploadNetLog(dump, netQuality)` → `ClientNetLogStore` writes:

```text
{Game.Server ContentRoot}/logs/net-client/netlog-{yyyyMMdd-HHmmss-fff}-{connBit}.json
```

Envelope fields: `savedAtUtc`, `connectionId`, `characterName`, `userAgent`, `netQuality`, `contentRootRelativePath`, nested `dump`.

Admin (header `X-Account-Id: <admin account guid>`, e.g. seeded **TestAdmin**):

- `GET /api/admin/net-logs` — list recent files + paths
- `GET /api/admin/net-logs/{fileName}` — raw JSON

### 3.3 `dump.reason` caveat

Client `NetLogDumpPayload` includes optional `reason` (`log-off` / `quality-change` / `manual`). Server `ClientNetLogDumpDto` currently has only `Enabled` / `World` / `Ping`, so **reason is not persisted on the typed dump** (envelope still has `netQuality`). Sorting by reason needs a DTO/envelope extension.

---

## 4. How to interpret dump fields

### 4.1 World sample (`world[]`)

| Field | Meaning |
| --- | --- |
| `approxBytes` | Rough UTF-8 JSON size of the SignalR payload (console shows KB) |
| `applyMs` | Client time to apply that snapshot |
| `gapMs` | Time since previous `ReceiveWorldState` (High ~96 ms active; Mid ~150; Low ~240) |
| `tiles` | Length of `worldTiles` this packet (`-1` if null/omitted) |
| `tileStream` | String like `gen=12 off=0/1147 replace=1` or null for hot/patch-only |
| `stride` | Server `NetSendStride` (sim ticks between full sends) |
| `quality` | High/Mid/Low at sample time |
| `entities` / `npcs` | Counts (`npcs: -1` means omitted/unchanged) |

Console flags:

- **`FAT`** — `approxBytes ≥ 12_000` (~12 KB)
- **`SLOW-APPLY`** — `applyMs ≥ 12`

Post-#23/#28 phone captures: apply usually **≤1 ms**, FAT often **0**. If you see SLOW-APPLY again, suspect client rebuilds or giant replaces — not Ping alone.

### 4.2 TileStream generation patterns

- `replace=1` + `off=0/N` — new full-neighborhood generation opening (~9–12 KB in Wei).
- Rising `off` with same `gen` — healthy drip drain.
- Climbing `gen` every few seconds with changing `total` (e.g. 1120→1147→1115) — **restream storm** (something mutating visible set or bumping geometry). After #27/#28, idle Wei should be mostly **hot-only ~3–5 KB** without stream; residual streams ⇒ hunt remaining `_worldGeometryVersion++` or neighborhood churn.

**Stream busy %** (analysis heuristic): fraction of WS samples with non-null `tileStream`. High busy on Low (e.g. 63%) correlates with choppy feel and Ping spikes even when KB looks “small.”

### 4.3 Ping samples (`ping[]`)

| Field | Meaning |
| --- | --- |
| `rttMs` | Hub `Ping` round-trip |
| `spike` | `rtt ≥ 70` **or** jump `≥ +35` vs prior OK ping |

Spikes often line up with drip bursts / generation opens, **not** with `applyMs`. Short High windows during streams can show worse p50 than Mid idle (sample bias) — compare settled tails (e.g. Mid last pings 68/68/68).

### 4.4 Feel vs Ping (playtest verdict)

From Addy/Android Wei captures (2026-12-13):

- **High feels best** because updates arrive more often (~10 Hz), not because Ping is lower.
- **Mid** settled RTT best in that retest.
- **Low** can look calm early then suffer high stream-busy + rare large spikes when restreams overlap slow drip drain.

Prefer **Mid** for stable Ping; **High** for LAN / feel. Re-test after #28: expect stream busy ≈ sparse, RTT near Mid’s ~68 ms even on High feel.

---

## 5. Key findings (do not rediscover)

1. **Bandwidth history:** Full 20 Hz tiles ≫ cadence alone ≫ need chunked streams ≫ need keep-until-replace ≫ need quality budgets ≫ need dirty patches.
2. **High = update rate; Mid = steadier RTT** in measured phone captures.
3. **Ping spikes ≠ apply cost** — apply stayed sub-ms while SignalR/tile drip saturated RTT.
4. **Stream-busy kills Low** — small tiles/msg + slow drip means a restream occupies the pipe longer.
5. **Null means keep** for NPCs/tiles; never treat omitted arrays as empty clears (except explicit empty NPC clear).
6. **Day/night:** always send TOD on drips; never default-missing to hour 0.
7. **Flora health** must not bump broadcast geometry version; use dirty patches.
8. **Quality-change must flush/upload** the ring buffer or multi-preset sessions lose High/Mid evidence.
9. **`localStorage.cradle_net_log` is a flag only** — dumps live in memory until upload.

---

## 6. Extension hooks / next suspects

When debugging new freezes or Ping spikes, check these first:

| Suspect | Where to look |
| --- | --- |
| Unexpected full TileStream | Any `_worldGeometryVersion++` outside map-load / terrain sculpt; `wantFullTileStream` conditions in `BuildWorldStateSnapshotLocked` |
| Neighborhood total thrash | Tile add/remove at perception edge changing `GetTilesInNeighborhood` counts between gens |
| Drip still too hot on High | `TileDripIntervalTicks` vs sim tick rate; consider tying drip Hz to Mid when RTT spikes |
| Adaptive quality | Not implemented — optional auto Mid→Low when RTT > N ms for M probes |
| Compact SelfCore / MessagePack | Hot packets still JSON; SelfCore deltas would cut idle KB further |
| Persist `dump.reason` | Add to `ClientNetLogDumpDto` and/or envelope in `ClientNetLogStore.SaveAsync` |
| Admin UX | `/admin` UI for net-log list (API exists; console/fetch today) |
| Tests | `TickEngineTests` covers quality strides, stream caps, flora no-restream, dirty patches — extend when changing send policy |

Playtest loop:

1. Phone on LAN (`http://0.0.0.0:5150` bind — never localhost-only).
2. Stand idle in Wei → Log ON → sample High / Mid / Low (each quality change uploads).
3. Log OFF → `GET /api/admin/net-logs` → compare stream busy %, max KB, ping p50/max, gen cadence.
4. Expect after #28: idle hot-only dominant; full stream rare (chunk move / force / 60 s / terrain).

---

## 7. Related docs

- [ARCHITECTURE.md](ARCHITECTURE.md) — SignalR hub surface, `GameLoop` broadcast.
- [CHUNK_WORLD.md](CHUNK_WORLD.md) — global chunk lattice / silent edges (why zone change is not a restream).
- [MARS_PLAYTEST.md](MARS_PLAYTEST.md) — phone LAN bind + restart.
- [GAME_SYSTEMS.md](GAME_SYSTEMS.md) — world/TOD systems that interact with snapshots.
- [ROADMAP.md](ROADMAP.md) — milestones; networking hardening landed as incremental PRs #20–#28; Valley continuity #42–#49.
