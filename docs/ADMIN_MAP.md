# Cradle RPG — Admin Valley Map (`docs/ADMIN_MAP.md`)

Phase-4 designer tools for the **chunk world layer**: placements, EdgeLinks, walkable paint, edge-height bake, teleport-to-edge. Shipped in PR **#46** (map v1 with #44; polygon rings with #47).

Related: [CHUNK_WORLD.md](CHUNK_WORLD.md), [SACRED_VALLEY.md](SACRED_VALLEY.md), [ARCHITECTURE.md](ARCHITECTURE.md).

---

## 1. URLs & files

| Surface | Path |
| --- | --- |
| Page | `/admin/map` → `src/Game.WebClient/admin-map.html` |
| Client | `src/Game.WebClient/src/admin-map.ts` |
| API DTOs | `src/Game.Server/Contracts/ChunkWorldAdminRequests.cs` |
| Routes | `src/Game.Server/Program.cs` (`/api/admin/chunk-world/*`) |
| Runtime | `ChunkWorldLayer` + `ChunkWorldEditStore` (`ServerConfigs` prefix `ChunkWorld:`) |
| Auth | Admin-gated: header `X-Account-Id` = admin account GUID (seeded **TestAdmin**, no password yet) |

LAN (Mars Debug): `http://mars:5150/admin/map` or `http://192.168.3.33:5150/admin/map`.

Mobile hygiene: `100dvh` page, touch-sized nudge buttons (±1), responsive tool grid — no drag-on-canvas (phone-first).

---

## 2. Map DTO (`GET /api/admin/chunk-world`)

Returns:

- **`placements[]`** — `zoneId`, `originGX/Y`, flips, AABB (`minGX`…), `hasPolygon`, `polygon[{gx,gy}]`
- **`edges[]`** — `label`, `zoneA/B`, bounds, `isWalkable`
- **`sessions[]`** — live character name, `zoneId`, global `x/y`

Canvas draws polygon fills (not only AABB rects) and EdgeLink segments.

---

## 3. Edit APIs

All under `/api/admin` with admin header. Successful mutating calls persist via `ChunkWorldEditStore` and return `{ message, map }`.

| Method | Route | Purpose |
| --- | --- | --- |
| `GET` | `/chunk-world` | Full map DTO |
| `PUT` | `/chunk-world/placements/{zoneId}` | Nudge / set zone origin (`deltaGX/GY` or absolute); optional `shiftLinkedEdges` |
| `PUT` | `/chunk-world/edges/{label}` | Nudge EdgeLink bounds |
| `POST` | `/chunk-world/edges/{label}/walkable` | Body `{ isWalkable }` — blocks silent membership when false |
| `GET` | `/chunk-world/bake-preview?edgeLabel=` | Δh samples along one edge (heatmap overlay) |
| `POST` | `/chunk-world/bake` | Apply edge-height bake (optional label filter) |
| `POST` | `/chunk-world/teleport-to-edge` | Move a live character to edge midpoint (debug) |
| `POST` | `/chunk-world/reset` | Clear all `ChunkWorld:*` overrides → catalog defaults |

Persistence: catalog deltas only (origins / edge bounds / walkable). Restart reloads overrides from SQL. Polygon rings stay catalog-authored (UI does not invent new verts yet).

---

## 4. What the UI does **not** do

- Create brand-new EdgeLinks (catalog owns the link set).
- Drag zones on canvas (use ±1 nudge buttons).
- Rewrite SQL tile rows to global coords.
- Reseed mountain rings (one-shot `ValleyMountainRingsV1Seeded`).

---

## 5. Playtest checklist

1. Sign in as **TestAdmin** → open `/admin/map`.
2. Confirm clan triangle + stub pads + polygon fill (no large black voids after #49; no interior overlap after #48).
3. Edge labels visible for `Wei-Floor`, `Floor-Samara`, `Wei-Festival`, etc.
4. Nudge a stub origin ±1, refresh — persists across restart.
5. Paint an edge non-walkable → walk across in-world → membership should **not** flip; restore walkable.
6. Bake-preview heatmap on `Wei-Floor`; bake if Δh exceeds step comfort.
7. Teleport-to-edge for a session character; confirm landing on seam without wipe.
8. Reset overrides when done experimenting.
