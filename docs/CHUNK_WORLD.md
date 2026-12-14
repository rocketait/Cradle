# Cradle RPG — Chunk World Layer (`docs/CHUNK_WORLD.md`)

Authoritative reference for the **global chunk lattice**, silent zone membership, complex polygons, mountain rings, and related travel history (PRs **#42–#49**). Tip soft-seams (#43) were playtested and **replaced** by this layer (#44+).

Related: [SACRED_VALLEY.md](SACRED_VALLEY.md) (factions / zones / paths), [ADMIN_MAP.md](ADMIN_MAP.md) (Valley Map tools), [NETWORKING_AND_NETLOGS.md](NETWORKING_AND_NETLOGS.md) (global TileStream), [MARS_PLAYTEST.md](MARS_PLAYTEST.md).

---

## 1. What shipped (master tip)

| PR | Merge SHA (short) | What |
| --- | --- | --- |
| **#42** | `ab1610b` | Continuous corridor tip travel (ZoneId change at road mouths; still zone-local XY). |
| **#43** | `b13945f` | Soft zone seams (ghost tip remaps) — **superseded / removed**. |
| **#44** | `ceb5fc9` | Phase 1 chunk world: global XY, silent edges, height bake, admin map v1, soft-seam delete. |
| **#45** | `8ed3b73` | Phase 3: rest-of-Valley stub pads + EdgeLinks on same lattice. |
| **#46** | `98d38a6` | Phase 4: admin edge edit tools (`ChunkWorld:*` SQL). |
| **#47** | `2394352` | Complex polygons, mountain rings, path V3 curved trails. |
| **#48** | `1bb4ff8` | Tessellate polygons — **no interior overlap**. |
| **#49** | `05a2a94` | Fill interstitial gaps to **nearest-pad midlines** (new EdgeLinks). |

Current `master` tip after #49: **`05a2a94`**.

---

## 2. Architecture invariants

| Rule | Detail |
| --- | --- |
| Authoring stays zone-local | SQL `WorldTiles` / `TerrainVertices` keyed by `(ZoneId, localX, localY)`. |
| Compose-at-load | `WorldMap` builds **global** indexes from `ZonePlacement` origins (+ flip). No SQL rewrite of tile rows to global. |
| Player feet = global XY | After EnterWorld migrate, character `(X,Y)` is global. Zone membership can change without rewriting XY. |
| Client = chunks only | Geometry keyed by global tile/chunk coords; **no** tip teleport / soft rebase on `zoneId` change. |
| Streaming | `ChunkCoord.ChunkSize = 16`, `PerceptionChunkRadius = 1` → **3×3** global neighborhood (`GetTilesInGlobalNeighborhood`). |
| `ZoneId` remains | Affiliation, danger, NPC ownership, admin brushes, aura cells — updated by silent membership. |
| Not a megazone | Do **not** collapse all Valley content into one `ZoneId`. |

Primary types:

| Type / class | Path |
| --- | --- |
| `ZonePlacement`, `EdgeLink`, `ZonePlacementCatalog` | `src/Game.Core/Simulation/ZonePlacementCatalog.cs` |
| `ChunkWorldLayer` | `src/Game.Core/Simulation/ChunkWorldLayer.cs` |
| `ChunkWorldEditStore` | `src/Game.Core/Simulation/ChunkWorldEditStore.cs` |
| `SacredValleyMountainRingCatalog` | `src/Game.Core/Simulation/SacredValleyMountainRingCatalog.cs` |
| `WorldMap` global queries | `src/Game.Core/Simulation/WorldMap.cs` |
| Silent membership | `TickEngine.StepZoneMembership` in `src/Game.Core/Simulation/TickEngine.cs` |
| Tests | `tests/Game.Tests/ChunkWorldLayerTests.cs` (+ SacredValley filters) |

---

## 3. Placements (frozen origins)

Clan triangle (Phase 1 — do not move without regenerating edge bake + playtest):

| Zone | Origin `(OriginGX, OriginGY)` | Flip | Notes |
| --- | --- | --- | --- |
| `SacredValley_Floor` | `(0, 0)` | 1,1 | Hub |
| `SacredValley_Wei` | `(0, 160)` | 1,1 | North of Floor; shared seam `gy=80` |
| `SacredValley_Li` | `(0, -160)` | 1, **−1** | South; FlipY so south tip maps correctly |
| `SacredValley_Kazan` | `(-160, 0)` | 1,1 | West; shared seam `gx=-80` |

Rest-of-Valley stub origins (Phase 3; polygons later widened by #47–#49):

| Zone | Origin | Abuts (conceptually) |
| --- | --- | --- |
| `SacredValley_Border_Samara` | `(120, 160)` | Wei east |
| `SacredValley_HeavensGlory` | `(120, 240)` | Samara north |
| `SacredValley_Border_Yoma` | `(-120, 160)` | Wei west |
| `SacredValley_FallenLeaf` | `(-120, 240)` | Yoma north |
| `SacredValley_Border_Greatfather` | `(0, -280)` | Li south |
| `SacredValley_HolyWind` | `(0, -360)` | Greatfather south |
| `SacredValley_Border_Venture` | `(-200, 120)` | Kazan north |
| `SacredValley_GoldenSword` | `(-200, 200)` | Venture north |
| `SacredValley_SevenYearFestival` | `(0, 280)` | Wei north |
| `StartingValley_Center` | `(120, 0)` | Floor east |

Ownership: optional **`LocalPolygon`** (≥3 verts) → point-in-polygon; else AABB. AABB = polygon bounds for quick reject / admin. Tessellation rules: shared EdgeLink seams only, **no deep interior overlap**; interstitial voids expand to **nearest-pad midlines** (see #49).

---

## 4. EdgeLinks & silent membership

Crossing anywhere along a recorded walkable `EdgeLink` updates `ZoneId` with **no XY rewrite** and **no** full TileStream replace (neighbor chunks already stream).

Clan triangle labels: `Wei-Floor`, `Li-Floor`, `Kazan-Floor`.

Rest-of-Valley (subset): `Wei-Samara`, `Samara-HeavensGlory`, `Wei-Yoma`, `Yoma-FallenLeaf`, `Li-Greatfather`, `Greatfather-HolyWind`, `Kazan-Venture`, `Venture-GoldenSword`, `Wei-Festival`, `Floor-Samara`, `Floor-Yoma`, `Floor-Center`, `Venture-Yoma`, `Floor-Venture`, `GoldenSword-FallenLeaf`, `Festival-FallenLeaf`, `Festival-HeavensGlory`.

`EdgeLink.IsWalkable` gates silent membership (admin can paint blocked). Hub `TravelToZone` still hard-refreshes geometry to a landmark.

### Known stubs (graph / hub only — no physical abut)

| Pair | Why |
| --- | --- |
| **Floor ↔ Festival** | Festival sits north of Wei; Floor NE spur does not reach Festival pad as one abutment. Use Wei–Festival edge or hub travel. |
| **Li ↔ Venture** | Tips too far (~250) for one stub pad. Graph/hub remain; no silent Li–Venture EdgeLink. |

---

## 5. Mountain rings

`SacredValleyMountainRingCatalog` seeds sculpted ridges along each placement’s **global polygon** perimeter (`ServerConfigs` flag `ValleyMountainRingsV1Seeded`).

| Constant | Value | Role |
| --- | --- | --- |
| `RidgeCrestZ` | `3.15` | Crest height (flanks > `MaxWalkableSlope`) |
| `RidgeInnerZ` | `1.35` | Inner terrace |
| `RidgeWidth` | `3` | Inward ramp depth (tiles) |
| `PassHalfWidth` | `14` | Skip verts near walkable EdgeLink segments |

Schools get enclosed bowls; south approach / EdgeLink corridors stay open. Impassable borders are **real terrain**, not invisible AABB walls.

Seed path: `Program.cs` startup checks the flag → `BuildAllMountainRingVertices()` → persist terrain verts once.

---

## 6. Path network vs chunk edges

Corridors / signs (`SacredValleyPathNetworkCatalog`, flags `SacredValleyPathNetworkV1Seeded` / `V2` / `V3`) are **navigation content**. They do **not** define portals. Tip teleports and client soft-seam remaps are gone. V3 adds curved reconnect trails through Floor NE/NW lobes and border approaches.

---

## 7. History (do not reintroduce)

| Removed pattern | Why |
| --- | --- |
| Tip-only `StepCorridorHandoff` XY rewrite | Felt like a warp |
| Soft seams (#43): ghost mouths, `applySoftZoneSeamHandoff`, client `CORRIDOR_HANDOFFS` remap | Playtested worse than tip teleports |
| Client wipe-on-zone-change for edge walks | Breaks continuous feel |
| Single megazone | Unnecessary migration; streaming already 3×3 |

Design provenance (Project store, not in-repo): `docs/chunk-world-layer-plan.md`, `docs/complex-zone-shapes-plan.md`, `docs/zone-seam-continuity-options.md`.

---

## 8. How to extend

1. Add / reshape `ZonePlacement` in `ZonePlacementCatalog` (keep origins stable if possible).
2. Add `EdgeLink`s for every new shared walkable seam; expand mountain pass carve automatically from walkable edges.
3. Ensure polygons tessellate (no interior overlap; fill voids or accept intentional cliffs).
4. Cover in `ChunkWorldLayerTests` (`ResolveZone`, overlap, void, edge bake samples).
5. Check `/admin/map` polygons + edges; bake Δh if heights diverge.
6. Keep Wei dense-net first: do not raise perception radius or dump foreign villages into the stream.
