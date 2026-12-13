# Cradle RPG — Game Systems & Design Reference (`docs/GAME_SYSTEMS.md`)

This guide explains the implemented gameplay mechanics and Sacred Arts rules so any developer or AI assistant preserves the intended *Cradle*-inspired design feel.

---

## 1. Cultivation, Cores & Madra

### Continuous `CoreDensity` Progression (`CoreDensityScale.cs`)
Instead of resetting density to `0` at each advancement stage, `CoreDensity` is a **single monotonic value** across stages with clear breakpoints:

| Stage | `CoreDensity` Range | Base Max HP | Notes |
| --- | --- | --- | --- |
| **Foundation** | `0 – 100` | `100` | Starting stage. Soulspace locked. Can split core. |
| **Copper** | `100 – 200` | `140` | Unlocked via Breakthrough at `CoreDensity >= 100`. Unlocks **Copper Sight** (toggleable Vital Aura vision) and **Soulspace**. Can split core. |
| **Iron** | `200 – 300` | `200` | Supported in density scale & combat math; stage advancement rules expandable via `IStageRuleSet`. |
| **Jade** | `300 – 400` | `280` | Supported in density scale & combat math. |
| **Gold** (Low/High/True) | `400 – 500` | `380 / 500 / 650` | Supported in density scale & combat math. |

Because `CoreDensity` is continuous, **Vital Aura density comparison**, **affinity-shift resistance**, and **combat damage scaling** all compute directly from `CoreDensity` without stage-switch boilerplate.

### Madra density pool & cast scaling (`MadraDensityRules.cs`)
- **Effective pool** = displayed Madra × `CoreDensityScale.ToDensityRating` (Foundation ~0.60 → Copper ~1.25 → …). Display `MadraMax` is unchanged.
- **Cast spend** = authored cost × intensity ÷ pool factor → Foundation ~1–2 Striker casts from a full bar; denser cores pay less of the visible bar.
- **Duration / range** interpolate a stage table (Forger ~1s Foundation → ~16s Copper anchor → ~60s Jade); Enforcer/Ruler/Phantom Hands and Striker range use the same helpers.
- **Large Rulers** (authored cost ≥ 18 or power ≥ 1.05) hard-gate until Copper density.
- Damage stays on `CombatRules.ComputeDensityDamageMultiplier`. Deep dive: [MADRA_DENSITY.md](MADRA_DENSITY.md).

### Madra Fullness, Overcharge, Negative Deficit & Core Expansion
- Each `PlayerCore` tracks both **current `Madra`** and **`MadraMax`**, plus **`CoreDensity`**.
- **Overcharge (No Decay):** Players can cycle past `100%` MadraMax (overcharging). Overcharge persists (does **not** decay away) and stretches `MadraMax`.
- **Negative Madra (Deficit):** Players can push Madra below `0` at a steep **Channel Strain** penalty. Negative Madra also expands `MadraMax` slightly, but **Focusing (`CoreAction.Focus`) is forbidden while Madra is negative**.
- **Swing-Gated Capacity Growth:** Core capacity expansion (`MadraMax` growth) builds fatigue as you stay overcharged or depleted; gains slow down until your Madra swings across your per-character swing threshold (default `50%`, stored per character — not hardcoded).
- **Dry-Ground Internal Cycling:** Cycling without ambient Vital Aura still slowly expands `MadraMax` and trains passive regen (like Lindon's *Heaven and Earth Purification Wheel*), at much slower rates so finding rich Vital Aura remains rewarding.

### Channel Strain & Channel Burn
- Cycling, overcharging, focusing, casting, weaving, going negative on Madra, and rapid core-switching add **Channel Strain** (`0–100%`).
- Overcharging, Focusing, and especially **negative Madra** spike strain much faster than cycling below 50% fullness.
- Hitting `100%` Channel Strain triggers **Channel Burn** (default `10s` lockout, tunable in SQL), halting cultivation/casting and sealing **Soulspace** until channels recover.
- All personal multipliers (passive regen, strain sensitivity, swing threshold, rapid-switch strain) are stored as character/core stats in SQL rather than hardcoded constants.

### Aspects, Mixed Cores, Pure Madra & Multi-Core Splitting
- **Aspects (`SacredArtsTypes.cs`):** `Pure`, `Fire`, `Water`, `Earth`, `Wind`, `Life`, `Sword`, `Force`, plus Sacred Valley aspects `Light`, `Dreams`, `Venom`, `Heat` (aliases: `Dream`→`Dreams`, `Poison`→`Venom`).
- **Opposite Pairs (Cannot Mix / Cannot Cycle Into Each Other):**
  - `Fire` ↔ `Water`
  - `Heat` ↔ `Water`
  - `Earth` ↔ `Wind`
  - `Life` ↔ `Sword`
  - `Pure`, `Force`, `Light`, `Dreams`, and `Venom` have no opposite (so Wei Light+Dreams and Heaven's Glory Light+Heat can mix).
- **No Pure Vital Aura in the World:** `AuraAspects.WorldAuraAspects` excludes `Pure`. Pure Madra only enters a core via internal passive regeneration.
- **Pure Watering-Down Rule:** Pure Madra acts like water inside a mixed core — it boosts effective Madra pool usability for the core's non-Pure aspects while diluting/watering down aspect purity.
- **Mixed Aspect Cores & Path Goals (`CoreAspectMix.cs`):**
  - Cores store an aspect ratio dictionary (`AspectCompositionJson`).
  - Cycling compatible aura slowly blends/shifts the core's aspect mix; shifting from `Pure` is much faster, and higher `CoreDensity` resists shifting.
  - Players can set a **Target Aspect Ratio (Path Goal)** on a core (`TargetAspectRatioJson`), making cycling shift faster toward that ratio and harder to drift away from it.
- **Core Splitting (`SplitCore`):**
  - Allowed at **Foundation** or **Copper** stage.
  - Splits `MadraMax` **40% / 40%** (20% lost on split), preserving full `CoreDensity`.
  - Each core owns its own aspect mix, passive regen rate, cycling technique, target ratio, and bound techniques.
  - Switching cores rapidly incurs adjustable **rapid-switch Channel Strain**.

---

## 2. Cycling Techniques & Paper Doll Mini-Game

### 7 Built-in Cycling Techniques (`CyclingTechnique.cs`)
Each core selects its active cycling technique inside the Character Paper Doll window (pressing the quick-cycle button outside uses the last selected technique):

1. **Balanced Cycle** — Steady all-around Madra draw and strain.
2. **Core Wellspring** — Permanently grows the core's passive Madra regen rate (great in Foundation); slower fill & low capacity stretch.
3. **Purification Wheel** — `2.4x` core capacity growth & slower swing fatigue; `+65%` Channel Strain & slower fill.
4. **Ravenous Draw** — Much faster external intake; `0.55x` efficiency (drains ambient Vital Aura `~3.1x` faster).
5. **Still Water** — `-62%` Channel Strain (safe near full or deficit); slow intake.
6. **Aspect Imprint** — `2.6x` affinity blending speed; slower fill & `+20%` strain.
7. **Refining Filter** — Purifies a mixed core toward one chosen aspect and draws **only** that aspect from mixed aura; slower and wastes extra aura.

### Paper Doll Circulatory Mini-Game (`CyclingCirculator.cs` + `characterWindow.ts`)
- Displays the player's body, core(s), and Madra circulatory paths.
- **Controls:**
  - **Pressure:** Hold/tap to keep the vertical intensity bar inside the technique's sweet spot (decays when released).
  - **Breath:** Tap on the technique's rhythmic beat ring (different techniques have different breath tempos).
  - **Flip (R):** In **Cycling** mode toggles CW ↔ CCW flow. In **Techniques** mode reverses the **drawn path order** (first-made ↔ last-made) so weave starts at the opposite end; mid-weave progress is mirrored. See [SACRED_ARTS_EFFECTS.md](SACRED_ARTS_EFFECTS.md) §6.
  - **Expand / Contract:** Adjusts radial distance from the core (tight contracted circles suit Focusing; expanded-to-contracted paths suit pulling external Vital Aura).

---

## 3. Sacred Arts Technique Crafting & Casting

Accessible via the **Cycling / Techniques toggle** inside the Character Paper Doll (`TechniqueCatalog.cs`, `TechniquePathAnalyzer.cs`, `TechniqueWeaver.cs`, `TechniqueEffectCatalog.cs`).

**Deep dive (effects, fields, haulers, Flip, Condensed Stone, admin split):** [SACRED_ARTS_EFFECTS.md](SACRED_ARTS_EFFECTS.md). **Cast cost / duration / range by density:** [MADRA_DENSITY.md](MADRA_DENSITY.md).

- **4 Sacred Arts Pillars:**
  1. **Striker** — Paths extend down limbs (beams, blasts, flames, slashes). **Life** heals self (with overheal fragility), withers living foes, and nurtures living flora; weak vs non-living matter.
  2. **Enforcer** — Aspect-flavored body buffs via `TechniqueEffectCatalog` (legs speed, arms strike, full-body mitigation / carry relief / Life HoT). Blink/leap hooks come later.
  3. **Forger** — Off-body constructs. Earth shield/orb also yields **Condensed Stone** (forged material, not Rough Stone). Force **Phantom Hands** orb spawns a timed PackAnimal hauler that dumps cargo on expire.
  4. **Ruler** — Intricate patterns that manipulate ambient Vital Aura; **fails if matching Vital Aura is not present**. Life Ruler is a healing sanctuary (no terrain crush). Fire/Water rulers also seed lingering world fields.
- **World field effects** (`WorldFieldEffectCatalog` / `_worldFields`): ephemeral Burn & Puddle patches with TTL, per-zone caps, evaporate/DoT/slow, merge + optional slow Burn spread. Burns deal DoT to **everyone in the footprint, including the creator**. Fire on resisted surfaces (stone/bare terrain) spawns with a shorter fuse and quenches faster each tick; wood/fuel surfaces linger longer. Water techniques / equipped **Wooden Bucket (Water)** Douse extinguish Burns; empty **Wooden Bucket** Gather Water fills from puddles or Water landmark aura (Azure Spirit Spring). Storm/Portal kinds are reserved with `CanPromoteToPersistent` for a later hybrid SQL promote path (spell-marked areas, system weather, portals).
- **Hauler mobility profiles** (`HaulerMobility`): Cart/PackMule stay ground-bound; Phantom Hands (and future Climbing Ram) may follow onto elevated stairs/floors via shared follow code + options.
- **32+ Aspect Blueprints & Personalization:**
  - Every character has a `PersonalPathSignature` seed so each player's optimal path subtly differs (built for deeper path uniqueness later).
  - Drawn strokes are **arc-length resampled** so dense pointer trails compare cleanly against long intricate Ruler patterns.
- **Per-Core Binding:**
  - Crafted techniques bind to a specific `PlayerCore` (`PlayerTechnique.CoreId`). Switching cores automatically swaps your active castable skill bar!

---

## 4. 3D World, Rolling Terrain, Vital Aura & Inspect

### Sacred Valley zones, day/night & NPC homes
Deep dive (extend clans/zones/teachers safely): [SACRED_VALLEY.md](SACRED_VALLEY.md).

- **Zones** (`SacredValleyZoneCatalog`): clan/school territories, border skirmish connectors, and the **Seven-Year Festival** grounds beside Wei — a circular white Orus-wood arena with clan seating, a four-school viewing box, and an open gathering plaza (not the half-year Spiritual Origin test). Always open year-round. Travel by walking corridor tips (`SacredValleyPathNetworkCatalog.Handoffs`); connection graph still gates hops.
- **Starts:** Wei / Li / Kazan at create (Wei recommended & weighted if rolled); core stays Pure. Schools join mid-game. One primary faction only; `FactionReputationJson` tracks standing for return/switch (join quest or rep ≥ 25).
- **Difficulty:** clan hearts safest; borders and school peaks scale hostile HP/damage up (`GetDangerMultiplier`).
- **Teaching:** most techniques/Paths via lesson/join quests; some fee or found-book unlock (`UnlockedTeachIdsJson`) before `LearnFromNpc`. Discovery lists: `DiscoveredTechniqueIdsJson` / `DiscoveredCyclingIdsJson`.
- **Day/night:** `TickEngine` advances `WorldTimeOfDayHours` (~20 real minutes per in-game day). Snapshots surface the clock on the player HUD (night tint); admins can set time under NPC tools. Tile-only TileStream drips must still carry authentic TOD (missing values historically snapped the client to night).
- **World-state networking & net logs:** Per-connection High/Mid/Low budgets, capped TileStream, keep-until-replace apply, dirty tile patches (no full Wei restream on flora/combat/build), and HUD **Log** dumps under `logs/net-client/`. Deep dive for bandwidth/Ping diagnosis: [NETWORKING_AND_NETLOGS.md](NETWORKING_AND_NETLOGS.md).
- **NPC schedules:** civilians Teach/work by day and **Sleep at `HomeX/Y`** at night (walk home before resting). Guards keep night patrol; vermin stay hostile.
- **Vertical melee reach:** small creatures (fox, hare, rat — `IsLarge == false`) need same-floor Z (`GuardRules.SameFloorVerticalReach`) to aggro or bite; they do not Z-teleport up towers. Large creatures may reach across stories.

### Runes, soulsmithing & companions
Deep dive: [RUNE_SOULSMITH_COMPANIONS.md](RUNE_SOULSMITH_COMPANIONS.md).

- **Runes (U):** flat page practice (`RuneCatalog` / `TryPracticeRune`); high resonance discovers glyphs + `inscribe-rune-*` recipes; `DiscoveredRuneIdsJson`.
- **Soulsmithing:** forms + dead matter + gems + Linking Rune → forge tools/prosthetics/hound core; prosthetic slots quest-unlocked (`body-slot-prosthetic-*`).
- **Taming:** only flagged sacred beasts (`SacredBeastCatalog.CanBeTamed`). Wind Fox: near-defeat treat **or** 3 kindness gifts → `TamedWindFox` PackAnimal; Stone Lizard not tameable. Construct hound + fox share companion follow / combat harry.

### 3D `(X, Y, Z)` Geometry (`WorldMap.cs` + `WorldTile.cs`)
- World structures are stored at `(ZoneId, TileX, TileY, Z)` where `Z` snaps to **0.25-unit** increments.
- **Tile Types:** `StoneFloor`, `WoodFloor`, `StoneWall`, `WoodWall`, `Railing`, `StairsNorth/South/East/West` (smooth `+1.0 Z` continuous ramps).
- **Hybrid Rolling Terrain (`TerrainHeightmap.cs`):** Continuous vertex heightmap (`dbo.TerrainVertices`) allows rolling hills, flattened building pads, and combat blast craters.
- **2.5D Visibility & Rendering (`worldCanvas.ts`):**
  - Default `Z = 0` ground is opaque (basements beneath aren't X-rayed from above).
  - Overhanging upper floors/roofs ghost smoothly as you walk under them so doorways and ground-level layouts remain readable without showing interior upper-floor details directly overhead.
- **Multi-Elevation Vital Aura (`VitalAuraField.cs`):**
  - Vital Aura has `Z` elevation (second floors can hold completely different aura than ground floors).
  - Depletes as players cycle it, regenerates from `dbo.AuraSources` and placed `GroundItem` props, and receives partial ambient release whenever Madra is expended on skills.
  - Visible only when **Copper Sight / Aura Sense** is toggled on.
- **In-World Inspect & Admin Builder:**
  - **Inspect mode** works for both normal players (item/tile/entity summary + direct **Pick Up** button on ground items) and Admins (exact `Z` height, tile durability, aura cell density/amount, coordinates).
  - Admins get live in-world **Build Brush** (with explicit Stop Building toggle) and **Terrain Sculpt Brush** (`Raise`, `Lower`, `Flatten`, `Reset`).
  - **Admin console split:** `/admin` = server tuning / world tools; `/admin/players` = accounts, characters, live sessions; `/admin/npcs` = NPC/monster tools (see [SACRED_ARTS_EFFECTS.md](SACRED_ARTS_EFFECTS.md) §7).

---

## 5. Combat, Health, Destructible World & Live Tuning

### Density-Scaled Combat & Weaknesses (`CombatRules.cs`)
- **Targets with Health:** Players, 3D World Tiles (`StoneWall` 400, `StoneFloor` 360, `WoodWall` 180, `WoodFloor` 150, `Railing` 100, `Stairs` 220), and Terrain Vertices (`GroundHealth` default 300; breaking a terrain vertex craters it downward by `-0.25 Z`).
- **Continuous Core-Density Damage Scaling:** Uses `DensityStepPerStage` (default `0.80`) and `DensityDamageExponent` (default `2.4`) so higher stages hit dramatically harder (e.g., Jade dealing ~5.7x Copper damage by default).
- **Elemental Weaknesses & Resistances:**
  - **Wood:** Weak to `Fire` (`2.20x`), `Sword` (`1.45x`), `Force` (`1.25x`); resists `Water`/`Life` (`0.65x`).
  - **Stone:** Weak to `Earth` (`1.85x`), `Force` (`1.65x`); resists `Fire` (`0.65x`), `Sword`/`Wind` (`0.75x`).
  - **Terrain:** Weak to `Earth` (`2.40x`), `Force` (`1.75x`), `Water` (`1.35x`); resists `Fire`/`Wind` (`0.55x`), `Sword` (`0.60x`).
  - **Players:** Opposite aspect deals `1.35x`; matching aspect resists (`0.75x`); `Pure` Madra deals `1.15x` (disrupts spirit channels cleanly).
  - **Destruction loot (`ResourceDropRules`):** Any method that breaks a tree/rock/bush/structure still drops salvage. Preferred harvest aspects add `+2` quantity (`Sword`/`Force` on timber, `Earth`/`Force` on stone, `Life`/`Sword` on brush). **Fire** is the exception on woody targets: trees, bushes, and wooden structures drop **Charcoal** instead of Cut Wood / Plant Fiber (rocks still drop Rough Stone).

### SQL-Backed Live Tuning & Stateful Presets (`GameTuningOptions.cs`, `TuningPreset.cs`)
- Live tuning knobs live in `dbo.ServerConfigs` under `Tuning:*` and apply immediately in `/admin` with `step="any"` decimal inputs (includes a **Trade Skills & Loot** section: XP flat/percent for primary & parent, curve, speed/yield/quality caps, soft-gate penalty, and global `LootDropRateMultiplier`).
- **Stateful Presets:** Built-in presets (`Balanced`, `Cradle Steep Tiers`, `Fast Testing`) and custom presets are saved in SQL (`TuningPreset:*`). Editing values while a preset is active updates **that saved preset** so switching presets never wipes your tuning work (built-ins also offer a **Reset Preset** button to restore factory defaults).

### Trade Skills Tree (`SkillCatalog.cs`, `SkillRules.cs`, `PlayerSkills`)
- Wurm-inspired mundane skills (separate from Sacred Arts hotbar techniques). Tree definitions + action bindings are **data in `SkillCatalog`** — add/rearrange skills there without touching Dig/Mine/Repair call sites (those use `SkillActionKinds` tags).
- Progress persists per character in `dbo.PlayerSkills` (write-behind with cores/techniques). Levels 1–100 (tunable).
- **XP:** most to the primary skill for the action; a tunable flat + % share to the parent.
- **Effects (per skill flags):** Speed (shorter timers), Yield (more loot/dirt), Quality (stronger repairs / tougher builds). Digging has Speed+Yield, not Quality.
- **Gates:** soft gate slows/weakens under a skill's SoftGateLevel; hard gates hide deep children (e.g. Fine Carpentry until Carpentry 20) so players don't see the far end of long lines.
- **Sacred Arts mirror:** `Mana Manipulation` gains XP when casting/weaving; soft Madra-cost relief only — does not rewrite technique tables. Sibling practice skills (`Madra Regen`, `Channel Toughness`, `Channeling Power`) feed combat scales with **small** skill ceilings (items/buffs stay the large lever).
- **Combat skills:** `Fighting` parent with `Swords` / `Spears` / `Crushing` children. Weapon attacks grant XP from action id (`slash`→Swords, `thrust`→Spears, `crush`→Crushing) and raise melee power + physical resists.
- **Per-skill admin overrides** (`SkillTune:*`) and labor cast defaults live on catalog bindings; celebrations toast skill level-ups, technique mastery, and breakthroughs.
- Client: **Skills (K)** modal with expandable tree.
- **Extension how-to:** see [ITEMS_AND_SKILLS.md](ITEMS_AND_SKILLS.md). Material spend/deposit for any system: [INVENTORY_ACCESS.md](INVENTORY_ACCESS.md).

### Player Attributes & Skill→Stat Gains (`PlayerStatRules.cs`, `SkillStatCatalog.cs`)
- Derived (not SQL columns): **STR / CON / DEX / Quickness**, slash/crush/thrust **resists**, and Sacred Artist combat scales.
- **Stage scaling:** base attributes rise continuously with `CoreDensity` (`10 + density/100 * 5`).
- **Affinities:** active-core aspect mix nudges attributes/resists (Force→STR/crush, Wind→Quickness, Earth→CON, Sword→DEX/slash, Life→CON/thrust, etc.).
- **Skill gains:** data-driven `SkillStatCatalog` (e.g. blacksmithing→STR, carpentry→DEX). Soft climb — near-zero early, full ceiling near skill 100.
- **Wiring:** STR/weapon skills → melee `powerMultiplier`; physical resists → `CombatRules.ComputeDamage`; CON → MaxHealth + HP regen; Quickness → move speed; Channeling Power → technique/Enforcer power (via existing `TechniqueEffectCatalog` power arg); Madra Regen / Channel Toughness → passive regen & strain multipliers.

---

## 6. Multi-Container Inventory, Drop/Place & Dynamic Item Aura

Implemented in `InventoryModels.cs`, `InventoryRules.cs`, `TickEngine.Inventory.cs`, and `inventoryWindow.ts`:

### Storage Containers & Distinct Roles
| Container Type | Scope | Role & Constraints |
| --- | --- | --- |
| **Hands** (`Hands`) | Personal | Carries **Large/Huge** heavy items (e.g., `Hewn Quarry Stone`, `Ancient Sword Rack`, `Timber Beam`) that don't fit in pockets/backpacks. Carrying `> 25 kg` applies movement encumbrance (down to `65%` speed). |
| **Pockets** (`Pockets`) | Personal | Many quick-access slots for **Tiny/Small** items only (scales, fruit, salves, flint). |
| **Backpack** (`Backpack`) | Personal | General **Medium** & smaller storage. Can be **Set Down / Equipped** (`ToggleContainerEquip`), toggling availability. |
| **Soulspace** (`Soulspace`) | Personal | Strictly **private & unstealable** (`IsPrivate = true`, `IsStealable = false`). Locked at Foundation stage; temporarily sealed during **Channel Burn**; unavailable when knocked out. |
| **WorldChest** | World | Stationary shared/nearby storage (`3.5`-tile horizontal reach, `1.25` vertical delta). |
| **Cart** & **PackAnimal** | World | High-capacity haulers for bulky goods; players can **Follow Me (Hitch)** or **Park** them (`ToggleContainerFollow`) so they travel alongside you in 3D space. |
| **Workbench / Sawmill / Forge** | World | Mundane craft stations (tiny non-stealable storage). Players craft station kits and **Place** them; stand in reach and open **Craft (R)**. Most recipes hard-require a matching station; hand-craft recipes gain speed/quality when nearby. New DBs no longer gift free valley stations. |
| **GroundItem** | World | Zero-migration placed/dropped item persisted as an `InventoryContainer` (`ContainerType = "GroundItem"`). |

### Drop, Place, Pick Up & Dynamic Item Vital Aura
- Players can **Drop** regular items or **Place** large/relic props from any accessible container onto the 3D world in front of them at their current `(X, Y, Z)`.
- Placed items render in 2.5D (`worldCanvas.ts` has custom art for `ancient-sword-rack`, `blackflame-brazier` with flickering flame, `hewn-quarry-stone`, `timber-beam`, and glowing ground tokens).
- **Dynamic Item Vital Aura:** Any placed item whose `ItemDefinition` specifies `EmittedAuraAspect` & `EmittedAuraStrength > 0` (e.g., `Ancient Sword Rack` -> Sword Aura, `Blackflame Brazier` -> Fire Aura, `Hewn Quarry Stone` -> Earth Aura, `Orus Fruit` -> Life Aura) immediately registers a live `WorldAuraSource` in `VitalAuraField` at relative elevation `Z = container.Z - terrainHeight`.

### Weapons, Tools & Item Actions (`ItemDefinition.ActionsJson`)
SQL item defs can list interactive actions (JSON array of `ItemActionSpec`). Actions are **only usable while the item is equipped** in the character's private `Equipment` container (Paper Doll slots), and are cast from the 1–8 world hotbar via SignalR `UseItemAction`:

| Kind | Effect | Starter examples |
| --- | --- | --- |
| **Attack** | Short-range melee ray (facing direction) damaging players, tiles, and terrain with the action's aspect | `Forged Iron Sword` Slash (Sword), `Ironwood Spear` Thrust (Force) |
| **Dig** | Terrain sculpt **Lower** on the tile in front of you | `Iron Shovel`, `Quarry Pickaxe` |
| **Flatten** | Terrain sculpt **Flatten** pad for building | `Iron Shovel` |
| **Raise** | Terrain sculpt **Raise** | (extensible via SQL) |
| **Mine** | Heavy Earth-aspect strike that also gouges terrain | `Quarry Pickaxe` |
| **Repair** | Timed mend of a damaged built structure in reach (spends Cut Wood or Rough Stone when the cast finishes) | `Iron Hammer` |
| **Build** | Opens player Build mode to place stone/wood walls, floors, railings, and stairs (spends Rough Stone / Cut Wood in reach) | `Iron Hammer` |
| **Dig / Raise / Flatten** | Terrain sculpt; Dig & Flatten-down grant **Dirt** (prefer hitching Cart/Pack, then bags); Raise & Flatten-up spend Dirt from bags, carts, or ground piles in reach | `Iron Shovel` |

Actions share a short per-player cooldown (`ItemActionCooldownRemaining`). Dig / Flatten / Raise / Repair / Build share one skill-scaled labor cast bar (`RepairCastRemaining` / `RepairCastLabel`); walking out of reach (including Z) or unequipping the required tool cancels without spending materials. New characters start with a sword, shovel, and hammer in Backpack; spear and pickaxe ship in the Valley Supply Chest seed (when world containers are first created). See [ITEMS_AND_SKILLS.md](ITEMS_AND_SKILLS.md) to add tools, tiles, or skills.

### Paper Doll Equipment (`ItemDefinition.EquipSlot`)
- Slots: `Head`, `Amulet`, `Weapon`, `Robe`, `Ring`, `Boots` (`EquipSlots`). Items with a SQL `EquipSlot` can be equipped from any available non-ground container (Character page slot picker or the Inventory **Equip** button) via `EquipItem`; `UnequipItem` returns gear to Backpack → Hands → Pockets → Soulspace.
- Equipped gear lives in a personal `Equipment` container (`ContainerType = "Equipment"`, one item per slot, lazily created for existing characters). Plain transfers into it are rejected — it only changes through Equip/Unequip. Equipping into an occupied slot swaps the old item back to the source container.
- **Hotbar:** `PlayerCoreSnapshot.EquippedActions` lists every action on equipped gear (Weapon slot first). The client's 1–8 hotbar shows the active core's bound techniques first, then equipped item actions, capped at 8.
- Picking the item back up (from the Inventory modal or directly via the Inspect Card's **`Pick Up`** button) deletes its `GroundItem` row from SQL and immediately removes its dynamic Vital Aura source.
