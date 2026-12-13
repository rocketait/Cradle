# Cradle RPG — Sacred Arts Effects & World Fields (`docs/SACRED_ARTS_EFFECTS.md`)

Deep dive for the **technique effect catalog**, **Life heal/wither**, **ephemeral world fields**, **hazard quench / self-damage**, **Flip path order**, **Condensed Stone**, **Phantom Hands / hauler mobility**, and the split **admin** surfaces landed with the sacred-arts finish (merged via PR #1).

Keep cast logic in catalogs (`TechniqueEffectCatalog`, `WorldFieldEffectCatalog`, `HaulerMobility`) — `TickEngine.TryCastTechnique` should **execute** specs, not grow nested aspect switches.

Related overview: [GAME_SYSTEMS.md](GAME_SYSTEMS.md) §3. Cast spend / duration / range by core density: [MADRA_DENSITY.md](MADRA_DENSITY.md) (`TickEngine` applies `MadraDensityRules` around these effect specs — do not bake stage tables into this catalog). Companion haulers from soulsmith / taming: [RUNE_SOULSMITH_COMPANIONS.md](RUNE_SOULSMITH_COMPANIONS.md). Architecture / API: [ARCHITECTURE.md](ARCHITECTURE.md).

---

## 1. Technique effect catalog (`TechniqueEffectCatalog.cs`)

Central place for Sacred Arts cast modifiers. Add rows/fields here when introducing blink, leap, new Enforcer flavors, etc.

### Enforcer (`ResolveEnforcer`)

| Target | Role | Notable aspect flavors |
| --- | --- | --- |
| **Legs** | Move-speed burst | Fire: short high burst; Water: longer sustain; Wind: high speed; Force: mild carry relief |
| **Arms** | Strike power for follow-up Strikers | Sword / Force / Fire emphasize `StrikePowerBonus` |
| **FullBody** | Mitigation + strain relief | **Earth:** strong mitigation + **carry encumbrance relief**; **Life:** HoT + overheal capacity, soft mitigation; **Pure:** balanced cloak |

All durations / bonuses scale with technique `power` (clamped ≥ 0.25). Strain reduction and mitigation are clamped so stacks stay playable.

### Life Striker (`ResolveLifeStrike`)

Life Striker is **not** a normal damage ray:

- Heals the caster (`HealAmount`, with `OverhealFraction` into **Vital Overflow**).
- Applies **Wither** to living foes (duration, move penalty, damage-taken amp).
- Soft direct damage (`BaseDamageScale` ~0.35 of a normal strike).
- Life remains weak vs non-living materials (wood/stone/terrain) in `CombatRules`.

### Life overheal & Wither (runtime)

| Buff / debuff | Effect |
| --- | --- |
| **Vital Overflow** | Temporary over-max health pool from Life heal/Enforcer HoT. Decays over time. While overflow &gt; ~0.5, incoming damage is **amplified** (fragility). |
| **Wither** | Move slow + incoming damage amp for its remaining seconds. Applied by Life Striker rays. |

Ruler **Life** domains heal allies in radius (sanctuary) instead of crushing terrain.

### Forger helpers

| Helper | When | Result |
| --- | --- | --- |
| `CreatesCondensedStone` | Earth + Shield or Orb | Deposits **Condensed Stone** into inventory reach (quantity from `CondensedStoneQuantity`) |
| `IsPhantomHandsForger` | Force + Orb | Spawns timed **Phantom Hands** PackAnimal hauler (`PhantomHandsDurationSeconds` = 180s) |

---

## 2. Condensed Stone

- Item id: `condensed-stone` (`ResourceDropRules.CondensedStoneId`).
- **Forged Earth Madra stone** — looks like quarry stone but is **not** Rough Stone.
- Excluded from default **build / repair** spends (`IsRepairMaterial` / build costs use Rough Stone / Cut Wood only).
- Agents and mundane recipes must treat it as a **distinct** material (never silently substitute for Rough Stone).

---

## 3. Phantom Hands & hauler mobility (`HaulerMobility.cs`)

### Profiles (`HaulerMobilityProfiles`)

| Profile | Stairs / elevated follow | Notes |
| --- | --- | --- |
| **Cart** | No | Ground-bound; slower follow |
| **PackMule** (default PackAnimal) | No | Ground-bound |
| **Phantom Hands** | Yes (stairs + elevated) | Faster follow; larger owner elevation gap; **expires** and dumps cargo |
| **Climbing Ram** | Yes (reserved) | Future permanent climber |

Follow stepping stays shared (`StepFollowingContainersLocked`); only `HaulerMobilityOptions` differ. SQL column `InventoryContainers.HaulerProfile` (+ optional expiry) backs ephemeral haulers.

### Phantom Hands cast flow

1. Force Forger Orb resolves via catalog → `SpawnPhantomHandsLocked`.
2. Creates / refreshes a PackAnimal-like container with `HaulerProfile = PhantomHands`, auto-follow, timed expiry.
3. On expire, cargo dumps to ground piles; container removed.

---

## 4. World field effects (`WorldFieldEffects.cs` + `TickEngine`)

Ephemeral sim list `_worldFields`. Kinds: **Burn**, **Puddle**, reserved **Storm** / **Portal**.

### Catalog defaults (summary)

| Kind | Duration | Radius | Pulse | Damage / pulse | Other |
| --- | --- | --- | --- | --- | --- |
| **Burn** | ~18s | ~1.15 | 0.85s | 4.2 | Spreads slowly; extinguished by water |
| **Puddle** | ~45s | ~1.35 | 1.0s | 0 | Move slow; evaporates |
| **Storm** / **Portal** | longer | larger | — | — | `CanPromoteToPersistent` for a future SQL promote path |

**Sources:** Technique (today), System / Environment (reserved).

### Who takes damage

Burn (and any damaging field) pulses call `ApplyAreaSkillDamageLocked(..., damageCaster: true)`.

**Environment hazards hurt everyone in the footprint — including the creator.** Do not reintroduce an owner skip for field DoT.

Puddles apply move penalty via `GetWorldFieldMovePenaltyLocked` (no DoT).

### Spawn hooks

| Cast | Field |
| --- | --- |
| Fire Striker impact | Burn at impact |
| Water Striker impact | Extinguish burns in radius + Puddle |
| Fire Ruler domain | Several Burns seeded in disk under caster |
| Water Ruler domain | Extinguish + Puddles in disk |

### Water extinguish / bucket

- Water techniques: extinguish bonus radius (`WaterTechniqueExtinguishBonusRadius`).
- **Wooden Bucket (Water)** item: extinguish radius `BucketExtinguishRadius`; empty bucket can fill from puddles.

### Caps & merge

- Per-zone caps (`MaxPerZone`); oldest/weakest fields drop when over cap.
- Nearby same-kind fields within `MergeRadius` reinforce intensity / duration / radius instead of stacking infinitely.

---

## 5. Hazard quench & fuel (surface interaction)

Surface material under a Burn comes from tiles/props (`ResolveSurfaceMaterialLocked`); bare ground is **Terrain** (Fire-resistant dirt).

Uses the same elemental multipliers as combat (`CombatRules.EvaluateElementalMultiplier`):

| Surface vs Fire | Behavior |
| --- | --- |
| **Resisted** (mult ≤ `ResistQuenchThreshold` 0.78) — stone, bare terrain | Shorter spawn fuse; **every tick** intensity drain + age acceleration |
| **Fuel** (mult ≥ `FuelMultiplierThreshold` 1.30) — wood | Longer spawn fuse; age slowdown so the burn lingers |

Constants live on `WorldFieldEffectCatalog` (`ResistIntensityDrainPerSecond`, `ResistAgeAcceleration`, `FuelAgeSlowdown`). Quench runs **every tick**, not only on damage pulses.

---

## 6. Flip path order (Techniques mode)

Paper Doll **Flip** / key **R**:

| Mode | Behavior |
| --- | --- |
| **Cycling** | Persistent CW ↔ CCW flow (`CyclingCirculator.ToggleFlowDirection`). Label: `CW ↻` / `CCW ↺`. |
| **Techniques** | Reverses the **drawn path** so weave runs the other way (`TechniqueWeaver.FlipPathOrder`). First-made ↔ last-made. Mid-weave progress is **mirrored** so the madra orb stays put. Label: `1st→Last` / `Last→1st`. |

Server: `TickEngine.ToggleCyclingDirection` → FlipPathOrder when `Weaver.IsTechniqueMode`. Client mirrors `drawnPath` immediately for rendering.

---

## 7. Admin surfaces

| URL | Page | Role |
| --- | --- | --- |
| `/admin` | `admin.html` / `admin.ts` | Server-wide: tick rate, tuning presets, aura spawn, world tools; links out to players/NPCs |
| `/admin/players` | `admin-players.html` / `admin-players.ts` | Accounts, characters, live sessions, cultivation grants — split so `/admin` stays settings-focused |
| `/admin/npcs` | `admin-npcs.html` / `admin-npcs.ts` | NPC/monster templates, AI/loot/XP, shops, guard threshold, world time, eat/sleep windows |

All three still use the same admin-gated `/api/admin/*` APIs (`X-Account-Id` + `Account.IsAdmin`). Seeded account: **TestAdmin**.

---

## 8. Agent checklist when extending Sacred Arts

1. Prefer **catalog rows** (`TechniqueEffectCatalog` / `WorldFieldEffectCatalog` / `HaulerMobility`) over new aspect `switch` nests in `TickEngine`.
2. Never spawn **Pure** world aura or Pure world fields.
3. Field DoT must keep **`damageCaster: true`** unless design explicitly changes hazard self-damage.
4. Condensed Stone ≠ Rough Stone for spend/craft/build.
5. Edit `src/Game.WebClient/`, never `wwwroot/`.
6. Add/adjust tests under `tests/Game.Tests/` (`TechniqueEffectTests`, `WorldFieldEffectTests`, weave Flip coverage in `TechniqueTests`).
