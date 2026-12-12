# Inventory Access API — Agent & Developer Guide

Use this façade whenever a gameplay system needs to **count, find, spend, or deposit** items without learning personal containers, hitching carts, reach rules, or ground piles.

**Code:** `src/Game.Core/Simulation/InventoryAccess.cs` (`IInventoryAccess`, `InventoryOpResult`, `InventoryStackHandle`)  
**Implementation:** `TickEngine.Inventory.cs` → `PlayerInventoryAccess` (private)  
**Related:** [ITEMS_AND_SKILLS.md](ITEMS_AND_SKILLS.md), [GAME_SYSTEMS.md](GAME_SYSTEMS.md) §6

---

## When to use it

| Need | Call |
| --- | --- |
| Soft-check before a timed cast | `Has(itemId, qty)` or `FindStack(itemId)` |
| Spend on complete (repair, build, raise) | `TrySpend(itemId, qty)` |
| Grant loot / dirt | `TryDeposit(itemId, qty, x, y, z)` |
| How much is available | `Count(itemId)` |

**Do not** open `_personalContainers` / `_worldContainers` or reimplement reach math from a new system. Route through `IInventoryAccess`.

---

## Search & deposit rules (baked in)

**Spend / Count / FindStack order**

1. Personal bags (Hands, Pockets, Backpack, Soulspace when available)  
2. **Hitching** cart / pack animal you own (even while trailing)  
3. Other in-reach world storage (chests, parked haulers within 3.5m)  
4. Ground piles in reach  

**Deposit order**

1. Hitching cart/pack (when in normal reach)  
2. Personal bags that can hold the item  
3. New / merge ground pile at the drop `(x, y, z)`  

Default reach: `InventoryRules.WorldContainerReachDistance` (3.5). Override with the optional `reach` argument when needed.

---

## How to obtain an access object

### Inside `TickEngine` (sim lock held)

```csharp
var inv = InventoryForLocked(player);

if (!inv.Has(ResourceDropRules.RoughStoneId, 2))
{
    // fail soft-check
}

var spend = inv.TrySpend(ResourceDropRules.RoughStoneId, 2);
if (!spend.Success) { /* cancel */ }

inv.TryDeposit(ResourceDropRules.DirtId, 1, dropX, dropY, dropZ);
```

Already wired for: **repair**, **dig/flatten/raise**, **build**, **destruction loot** (when a striker is present).

### From tests / connection id (takes the lock)

```csharp
var count = engine.CountItemsInReach(connectionId, ResourceDropRules.DirtId);
var spend = engine.TrySpendItemsInReach(connectionId, ResourceDropRules.DirtId, 1);
var deposit = engine.TryDepositItems(connectionId, ResourceDropRules.CutWoodId, 2, x, y, z);
```

These public helpers take the sim lock for you. Do not cache an `IInventoryAccess` across ticks — obtain it only via `InventoryForLocked` while already holding the lock.

---

## Adding a new system (checklist)

1. Under the `TickEngine` lock, get `var inv = InventoryForLocked(player)`.
2. Soft-check with `Has` / `FindStack` before starting casts.
3. On success / complete, `TrySpend` or `TryDeposit` — never partial-spend yourself.
4. Prefer item definition ids from `ResourceDropRules` / the item catalog, not magic strings.
5. If the action grants skill XP, call `GrantSkillXpLocked` with a `SkillActionKinds` tag (see [ITEMS_AND_SKILLS.md](ITEMS_AND_SKILLS.md)).
6. Add a focused unit test using `CountItemsInReach` / `TrySpendItemsInReach`.

### Example: future “cook stew” spend

```csharp
var inv = InventoryForLocked(player);
if (!inv.Has("orus-fruit", 2) || !inv.Has(ResourceDropRules.DirtId)) // placeholder ids
{
    return Fail("Missing ingredients.");
}
if (!inv.TrySpend("orus-fruit", 2).Success) return Fail("...");
inv.TryDeposit("stew", 1, ch.X, ch.Y, ch.Z);
```

---

## What stays outside this API

| Concern | Where |
| --- | --- |
| Equip / unequip / Paper Doll | `TryEquipItem` / `TryUnequipItem` |
| Hitch / park cart | `TryToggleContainerFollow` |
| Transfer between two known containers | `TryTransferInventoryItem` |
| Item definition schema / ActionsJson | SQL + `ItemActionCatalog` |
| Skill XP / cast timers | `SkillRules` / `PendingWorldAction` |

Those are intentional separate surfaces. The access API is only the **material economy** path.

---

## AI agent notes

- Prefer `IInventoryAccess` over copying `CollectMaterialSourcesInRangeLocked`.
- Hitching haulers are part of the pool — do not special-case cart ids in new features.
- All mutations must stay under `TickEngine`’s `_simLock` (the connection helpers lock for you; locked helpers assume the lock is already held).
- Edit `src/Game.WebClient/`, never `wwwroot/`.
