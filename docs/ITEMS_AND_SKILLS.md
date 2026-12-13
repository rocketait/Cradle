# Items & Trade Skills — Extension Guide

How Cradle wires **SQL item definitions**, **equipped tool actions**, **labor timers**, and the **Wurm-style skill tree**. Prefer editing catalogs and tables listed here over sprinkling new `switch` arms through `TickEngine`.

Related: [INVENTORY_ACCESS.md](INVENTORY_ACCESS.md) (generic Count/Spend/Deposit API), [GAME_SYSTEMS.md](GAME_SYSTEMS.md) (design rules), [ARCHITECTURE.md](ARCHITECTURE.md) (tables / hub), [ROADMAP.md](ROADMAP.md). Runes / soulsmith / tameable companions: [RUNE_SOULSMITH_COMPANIONS.md](RUNE_SOULSMITH_COMPANIONS.md).

---

## Mental model

```
ItemDefinitions.ActionsJson  →  ItemActionSpec (kind: Dig/Repair/…)
        ↓ equip to Paper Doll
UseItemAction / BuildWorldTile
        ↓
PendingWorldAction timer (skill-scaled)  →  complete → loot / terrain / tile
        ↓
SkillActionKinds tag  →  SkillCatalog binding  →  PlayerSkills XP + Speed/Yield/Quality
        ↓ (optional)
SkillStatCatalog      →  derived STR/CON/DEX/Quickness/resists / Sacred Artist scales
```

Combat weapon hits use action ids (`slash` / `thrust` / `crush`) → `PhysicalDamageTypes` → weapon skill XP + melee power. See `PlayerStatRules` / `SkillStatCatalog`.


| Layer | Lives in | Authoritative after first seed? |
| --- | --- | --- |
| Item stats, `ActionsJson`, `EquipSlot` | SQL `dbo.ItemDefinitions` (+ starter builders in `InventoryRules`) | **Yes — SQL** |
| Skill tree + action→skill map + default cast seconds | Code `SkillCatalog` | Code (progress rows are SQL) |
| Loot, build costs, repair materials, destruction XP tags | Code `ResourceDropRules` | Code |
| Global XP / effect knobs | SQL `Tuning:*` via `/admin` | **Yes — SQL** |
| Per-skill overrides | SQL `SkillTune:<skillId>:*` via `/admin` → Per-Skill Tuning | **Yes — SQL** |

Starter `BuildStarter*` helpers only run when seed flags say so. After that, edit SQL (or admin) — do not assume code builders rewrite live defs.

---

## Easy extension points (do these first)

### 1. Add or rearrange a trade skill

**File:** `src/Game.Core/Simulation/SkillCatalog.cs`

1. Add `Ids.MySkill` and a `SkillDefinition` (parent, `SkillEffectFlags`, soft gate, optional `RevealRequiresParentLevel`, `SortOrder`).
2. If gameplay grants XP for it, add a `SkillActionKinds` constant in `SkillModels.cs` and a `SkillActionBinding` (set `DefaultCastSeconds` when it is timed labor).
3. Call `GrantSkillXpLocked(player, SkillActionKinds.X)` (or `SkillRules.GrantActionXp`) from the finish path — Dig/Mine/Repair sites already use tags, so they do not need edits when you only reparent skills.

No migration: `PlayerSkills.SkillId` is a string. Admin Per-Skill Tuning picks up new catalog ids automatically.

### 2. Bind a simulation tag to a skill

**File:** `SkillCatalog` `ActionBindings` array.

```csharp
new(SkillActionKinds.Dig, Ids.Digging, Difficulty: 1f, DefaultCastSeconds: 1.4f),
```

- **Difficulty** scales primary XP.
- **DefaultCastSeconds** is the labor wind-up before skill Speed and `SkillTune:*:BaseCastSeconds`. Leave `0` for instant actions (fell-tree, cast-technique).

### 3. Put Dig / Repair / Build on a tool

**SQL** `ItemDefinitions.ActionsJson` (or `InventoryRules` starter seed for brand-new DBs):

```json
[
  {
    "id": "dig",
    "label": "Dig",
    "kind": "Dig",
    "power": 1,
    "range": 1.5,
    "aspect": "Earth",
    "cooldownSeconds": 0.75,
    "castSeconds": 0
  }
]
```

Rules:

- Item needs an `EquipSlot` (usually `Weapon`). Actions only run from the private `Equipment` container.
- `kind` must be in `ItemActionKinds` (`Attack`, `Cleave`, `Backstab`, `Dig`, `Flatten`, `Raise`, `Mine`, `Repair`, `Build`, `GatherWater`, `Douse`, `Chop`, `Till`, `Harvest`, `Butcher`). Add a new verb to that dictionary **and** a `case` in `TickEngine.TryUseItemAction`. Optional `areaRadius` / `backstabMultiplier` tune Cleave and Backstab.
- `castSeconds > 0` on the item overrides catalog defaults for that tool (Repair hammer uses this).
- Timed labor kinds (`ItemActionKinds.IsTimedLabor`) share one pending cast; walking out of reach (XY + Z) or unequipping cancels without spending materials.

### 4. Spend or deposit materials from a new system

**Do not** walk personal/world containers yourself. Use `IInventoryAccess` (`InventoryForLocked(player)` under the sim lock, or `CountItemsInReach` / `TrySpendItemsInReach` / `TryDepositItems` by connection). Full guide: [INVENTORY_ACCESS.md](INVENTORY_ACCESS.md).

### 5. New buildable / salvageable tile

**File:** `ResourceDropRules.cs` (keep these tables together):

| API | Purpose |
| --- | --- |
| `BuildCostFor` | What players spend to place |
| `MaterialForStructure` / `CanRepair` | What mends it |
| `GetDrops` | Salvage (include Fire→Charcoal if woody) |
| `IsPreferredHarvestAspect` | Aspect bonus |
| `DestructionSkillActionForTile` | XP tag on destroy |

Also ensure `WorldTileTypes` + client build brushes know the tile. Then wood vs stone XP lines resolve via:

- `RepairSkillActionForMaterial(materialId)`
- `BuildSkillActionForMaterial(materialId)`

### 6. Tune without code

| Knob | Where |
| --- | --- |
| Global XP flat/%, curve, speed/yield/quality caps, loot rate | `/admin` → Trade Skills & Loot (`Tuning:*`) |
| One skill’s XP mult, effect caps, soft gate, base cast | `/admin` → **Per-Skill Tuning** (`SkillTune:<id>:*`) |
| Item power/range/aspect/actions | SQL `ItemDefinitions` |

---

## Skill action tags (`SkillActionKinds`)

Stable strings used by simulation. Prefer new tags + catalog bindings over hard-coding skill ids in `TickEngine`.

| Tag | Primary skill (default catalog) | Typical source |
| --- | --- | --- |
| `dig` / `raise` / `flatten` | Digging | Shovel labor cast |
| `mine` | Mining | Pickaxe Mine |
| `chop-tree` | Woodcutting | Axe Chop swings |
| `till` / `harvest-crop` / `plant-seed` | Farming | Hoe Till, sickle/scythe Harvest, seed Plant |
| `butcher` | Hunting | Butchering knife on Animal Carcass (wildlife later) |
| `craft-food` / `craft-potion` | Cooking / Alchemy | Compost kitchen + herb tonics |
| `break-rock` | Mining | Destroy rock/stone structure |
| `fell-tree` | Woodcutting | Destroy tree / wood structure / aura trees |
| `break-bush` | Woodcutting | Destroy bush |
| `build-wood` / `build-stone` | Carpentry / Masonry | Hammer build cast |
| `repair-wood` / `repair-stone` | Repairing | Hammer repair cast |
| `process-wood` / `craft-wood` | Carpentry | Mundane craft book (planks, wood combines) |
| `process-stone` / `craft-stone` | Stone Cutting / Masonry | Reserved for stone craft recipes |
| `process-metal` / `craft-metal` | Blacksmithing | Mundane metal combines (not Soulsmithing) |
| `craft-rune` | Rune Crafting | Flat Runes page practice + plate inscription |
| `craft-soulsmith` | Soulsmithing | Forge form/gem/linking recipes (discovery-gated) |
| `cast-technique` / `weave-technique` | Mana Manipulation (mirror) | Sacred Arts (display XP only) |

**Farm tools & compost:** forge `iron-axe` / `iron-hoe` / `iron-sickle` / `iron-scythe` / `butchering-knife`. Matching tools grant yield bonuses on tree/grain/brush destroy (`ResourceDropRules.PreferredToolBonus`). Workbench compost feeds `simple-stew` (Cooking) and `herb-tonic` (Alchemy); rich compost / verdant tonic stay discovery-gated.

**Aura flora & sacred beasts:** `AuraTree` / `SacredAuraTree` tiles radiate Life Madra (`SacredFloraCatalog`); plant via aura-tree seeds. `SacredBeastRules` tracks Madra exposure → `IsSacredBeast` for future wildlife (butcher loot stubs ready).

Mundane crafting recipes live in `CraftRecipeCatalog` (`combine` / `process`). Soft skill gates + item-aware Craft book listing; `RequiresDiscovery` stays hidden. Most recipes hard-require a world station (`Workbench` / `Sawmill` / `Forge` container types); `AllowsHandCraft` opts into walking crafts with optional station speed/quality bonus. Execution: `TryCraftRecipe` / hub `CraftRecipe` → pending Craft cast → `IInventoryAccess` spend/deposit. UI: Craft (R). Condensed Stone is never a mundane input.

**Bootstrap (zero free stations):** hand-craft **Twist Cordage** → **Lash Rough Workbench** → Place the `workbench-kit` to deploy a Workbench. From there: **Frame Sawmill** / **Stack Field Forge** kits (Place to deploy), then Saw Planks / forge tools. Other early recipes: wooden pegs, herb poultice, shovel/pickaxe; discovery still covers Fine Weapon Haft and Seat Spearhead. Valley Supply Chest still seeds playtest mats. Entry points: Craft (R), inspect **Craft**, Inventory header **Craft**, station tab **Craft here**.

**Seeds / Farming:** seed items (`tree-seed`, `bush-seed`, `herb-seed`, …) use Inventory **Plant** (timed `plant-seed` → Farming). Living flora includes Sapling→Tree growth, Herb/Flower/Vine, and hostile **Thornvine**. Life Striker/Ruler nurture living flora HP (weak vs non-living).

**Discovery:** transfer a recipe’s full inputs into a matching craft station’s storage (existing world-container inventory). Skill-gated `RequiresDiscovery` recipes are marked known and persisted on `Characters.DiscoveredRecipesJson`. Example: Workbench + Carpentry ≥ 5 + 1× Wood Plank + 2× Cordage → Fine Weapon Haft.

**Cast times:** crafts use the shared labor cast bar (pending world action). Materials spend on completion; station speed bonuses shorten the bar (floor ~0.75s).

Helpers:

- `SkillCatalog.SkillActionForItemAction(itemKind)` — Dig/Raise/Flatten/Mine → skill tags.
- `SkillCatalog.GetDefaultCastSeconds(actionKind)` — catalog labor defaults.
- `SkillRules.DestructionActionKindForTile` → `ResourceDropRules.DestructionSkillActionForTile`.

---

## Labor cast pipeline

1. **Start:** `TryBeginSculptCastLocked` / repair begin / `TryPlayerBuildTile` sets `PendingWorldAction` (label, duration, reach anchor, material soft-check).
2. **Tick:** `StepPendingWorldActionLocked` — cancel on KO, out of reach, or missing required tool; else countdown.
3. **Complete:** spend materials, apply terrain/tile, grant Dirt/loot, `GrantSkillXpLocked`, short cooldown.
4. **Client:** `SelfCore.repairCastRemaining` / `repairCastLabel` drive the shared action bar for all labor; celebrations arrive on `SelfCore.celebrations`.

Duration = catalog/item base → per-skill `BaseCastSeconds` override → skill Speed (and soft-gate penalty).

---

## Celebrations

`CelebrationNotice` kinds drained once per snapshot:

- `SkillLevelUp` — whole level from trade-skill XP
- `TechniqueMastery` — bound technique hits ~100 mastery
- `Breakthrough` — stage breakthrough (e.g. Copper)

Enqueue only under the `TickEngine` lock via the private celebration helper.

---

## Sacred Arts mirrors

Skills marked `IsSacredArtsMirror` (Mana Manipulation) may gain XP from cast/weave tags for the Skills page, but **must not** change Madra formulas, density curves, or technique power. Keep cultivation logic in cores / `CombatRules` / weaver paths.

---

## Checklist: new timed tool action (example “Chop”)

1. `ItemActionKinds` — add constant to the canonical dictionary + `IsTimedLabor` if needed.
2. `TickEngine.TryUseItemAction` — implement behavior (or pending cast).
3. `SkillActionKinds` + `SkillCatalog` binding (+ `DefaultCastSeconds`).
4. SQL / starter `ActionsJson` on the axe.
5. Optional: `ResourceDropRules` if it creates new loot rules.
6. Tests in `Game.Tests`; client hotbar picks up `EquippedActions` automatically.
7. Document the tag in the table above.

---

## What not to do

- Do not edit `src/Game.Server/wwwroot/` (build output).
- Do not mutate inventory / skills outside `TickEngine` locks.
- Do not put Pure Vital Aura world sources or expose Soulspace to other players.
- Do not hard-code skill ids (`"digging"`) in labor finish paths — use `SkillActionKinds` + catalog.
