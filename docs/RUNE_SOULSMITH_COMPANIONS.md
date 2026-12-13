# Cradle RPG — Rune Crafting, Soulsmithing & Companions (`docs/RUNE_SOULSMITH_COMPANIONS.md`)

Deep dive for the **flat Runes page**, **soulsmith forge recipes**, **prosthetic body slots**, **construct pets**, and **selective sacred-beast taming** landed with PR #15.

Trade-skill tree context: [ITEMS_AND_SKILLS.md](ITEMS_AND_SKILLS.md). Hauler follow profiles also appear in [SACRED_ARTS_EFFECTS.md](SACRED_ARTS_EFFECTS.md) §3 (Phantom Hands). Valley teachers: [SACRED_VALLEY.md](SACRED_VALLEY.md).

---

## 1. Player-facing intent

- **Runes** are drawn on a **flat madra-flow page** (key **U**) — not the Paper Doll. Practice strokes to discover glyphs; craft blank plates and inscribed seals at a workbench.
- **Soulsmithing** binds kill **forms**, **dead matter**, **madra gems**, and a **Linking Rune** into tools/weapons (technique memory without personal weave), quest-gated **prosthetics**, and a **construct hound** companion.
- **Sacred beasts are not all tameable.** Wind Fox: near-defeat gift **or** repeated kindness. Stone Lizard: combat/loot only. Tamed beasts and soulsmith pets share **PackAnimal companion follow** (+ combat harry for combat profiles).

Climb-first / anti-wiki: most inscription and soulforge recipes use `RequiresDiscovery: true`.

---

## 2. Key types & files

| Area | Path |
| --- | --- |
| Rune definitions + scoring | `src/Game.Core/Simulation/RuneCatalog.cs` |
| Forms / gems / products / pets | `src/Game.Core/Simulation/SoulsmithCatalog.cs` |
| Tameable beast specs | `src/Game.Core/Simulation/SacredBeastCatalog.cs` |
| Future wildlife ascent stubs | `src/Game.Core/Simulation/SacredBeastRules.cs` (exposure → sacred; not live AI yet) |
| Practice + companion combat | `src/Game.Core/Simulation/TickEngine.RunesAndCompanions.cs` |
| Gift / tame hook | `TickEngine.Npcs.OfferGiftToNpc` + `_beastKindness` |
| Recipes | `src/Game.Core/Simulation/CraftRecipeCatalog.cs` (`combine-blank-rune-plate`, `inscribe-rune-*`, `soulforge-*`) |
| Skills | `SkillCatalog.Ids.RuneCrafting` (under Mana Manipulation), `Soulsmithing` (under Blacksmithing); actions `CraftRune` / `CraftSoulsmith` |
| Hauler profiles | `HaulerMobilityProfiles.SoulConstructHound`, `TamedWindFox` in `HaulerMobility.cs` |
| Equip slots | `EquipSlots.ProstheticArm`, `ProstheticEye` |
| Persistence | `PlayerCharacter.DiscoveredRuneIdsJson` (EF migration + `Characters.sql`) |
| Client | `src/Game.WebClient/src/runeWindow.ts` + hub `PracticeRune` |
| Tests | `tests/Game.Tests/RuneSoulsmithCompanionTests.cs` |

---

## 3. Rune crafting

### Roles (`RuneCatalog.Roles`)

| Id | Role | Starter known? | Soft gate skill | Inscribed item |
| --- | --- | --- | --- | --- |
| `rune-keep-away` | keep-away | **Yes** | 1 | `rune-keep-away` |
| `rune-straighten` | straighten | No | 2 | `rune-straighten` |
| `rune-linking` | linking | No | 3 | `rune-linking` |
| `rune-ward` | ward | No | 5 | `rune-ward` |
| `rune-focus` | focus | No | 4 | `rune-focus` |

Each `RuneDefinition` carries `CanonicalPoints` (flat 2D stroke). `ScorePath` resamples drawn vs canonical (0–100).

### Practice / discovery (`TryPracticeRune`)

1. Client draws on Runes (U) → hub `PracticeRune`.
2. Score ≥ **55** succeeds; may call `RuneCatalog.TryDiscover` → writes `DiscoveredRuneIdsJson`.
3. On first discover, marks craft recipe `inscribe-{runeId}` discovered and celebrates.
4. Soft gate on **known list for craft UI** (`GetKnownRunes` filters by skill level); practice-draw stays open for discovery (climb-first).
5. Admins get `revealAll` in the rune book snapshot.

### Items & recipes

- Material: `blank-rune-plate` (workbench `combine-blank-rune-plate` from Rough Stone + Plant Fiber; hand-craft allowed).
- Inscribe recipes: `inscribe-rune-keep-away` (visible), `inscribe-rune-straighten` / `inscribe-rune-linking` / … with `RequiresDiscovery: true` where non-starter.
- Linking seal is the soulsmith clasp — forge recipes consume `rune-linking`.

### How to add a glyph

1. Add `RuneDefinition` + canonical path helper in `RuneCatalog`.
2. Add inscribed `ItemDefinition` in `BuildItemDefinitions`.
3. Add `inscribe-rune-{id}` recipe (`RequiresDiscovery: true` unless starter).
4. Optionally teach via NPC recipe list.
5. Test practice discover + recipe unlock in `RuneSoulsmithCompanionTests`.

---

## 4. Soulsmithing

### Inputs

| Kind | Example ids | Notes |
| --- | --- | --- |
| **Forms** (kill memory) | `form-fire-striker`, `form-wind-enforcer`, `form-earth-forger` | `FormBinding`: aspect, technique type, display name, compatible gem |
| **Dead matter** | `remnant-bone`, `spirit-iron-shard` | Feedstock |
| **Gems** | `madra-gem-{pure,fire,wind,earth,life}` | Pure dilutes any form; else must match form aspect (`IsCompatibleGem`) |
| **Linking rune** | `rune-linking` | Required on soulforge recipes |

### Products (MVP)

| Recipe id | Output | Station |
| --- | --- | --- |
| `soulforge-emberform-cleaver` | `soulforge-emberform-cleaver` (Weapon + Fire ActionsJson) | Forge |
| `soulforge-gale-step-boots` | `soulforge-gale-step-boots` (Boots) | Forge |
| `soulforge-stonebulwark-orb` | `soulforge-stonebulwark-orb` (Weapon) | Forge |
| `soulforge-iron-arm` | `prosthetic-iron-arm` | Forge |
| `soulforge-copper-eye` | `prosthetic-copper-eye` | Forge |
| `soulforge-hound-core` | `soulforge-hound-core` (Use → awaken pet) | Forge |

All soulforge rows: `RequiresDiscovery: true`, `SkillActionKind = CraftSoulsmith`, soft skill gates.

Weapons carry baked technique-like `ActionsJson` so the hotbar works **without** personal Path binding.

### Prosthetics

- Slots: `EquipSlots.ProstheticArm` / `ProstheticEye`.
- Unlock teach ids in `UnlockedTeachIdsJson`: `body-slot-prosthetic-arm`, `body-slot-prosthetic-eye` (`SoulsmithCatalog.TryUnlockProstheticSlot` / `HasProstheticSlotUnlocked`).
- Equip only after unlock (quest-flavored limb loss / Copper Sight eye — teach key, not automatic).

### Construct pet

1. Craft / obtain `soulforge-hound-core`.
2. `TryUseItem` → `TryAwakenCompanionCoreLocked` → `CreateSoulConstructCompanion` with `HaulerProfile = SoulConstructHound`.
3. PackAnimal container: following, cargo slots, **combat harry** via `StepCompanionCombatLocked` (`IsCombatCompanionProfile`).

---

## 5. Selective sacred-beast taming

### Catalog (`SacredBeastCatalog`)

| Template | Tameable? | Paths | Companion profile |
| --- | --- | --- | --- |
| `sacred-wind-fox` | **Yes** | Gift `beast-treat` when HP ratio ≤ **0.28** (and &gt; 0.05), **or** **3** kindness gifts | `TamedWindFox` |
| `sacred-stone-lizard` | **No** | Combat / loot only (`CanBeTamed: false`, kindness req 99) | — |

Role: `NpcRoles.SacredBeast`. Starters seeded in `StartingValley_Center` (`BuildStarterBeasts`).

### Runtime (`OfferGiftToNpc`)

1. Preferred gift must match `PreferredGiftItemId`.
2. `TryEvaluateTame` — if not ready, kindness counter increments and message shows `kindness/N`.
3. On success: spawn PackAnimal companion (`CreateSoulConstructCompanion` with `TamedWindFox`), remove/retire the wild NPC as implemented in the gift path.
4. Combat companions **skip** tameable sacred beasts that are already low HP (≤ 35%) so the pet does not farm a bonding target.

Craft `beast-treat` via `CraftRecipeCatalog` (Life-laced dried meat).

### Shared follow path

Tamed fox + soulforged hound use the same PackAnimal follow stepper as carts/mules, with per-profile `HaulerMobilityOptions` (see `HaulerMobility.cs`). Prefer new companion profiles there — do not fork movement.

### Future wildlife (`SacredBeastRules`)

Exposure-seconds / density stubs for mundane species ascending to sacred (Valley Deer, Ironhide Boar, Spirit Owl). No live wildlife AI yet — do not document as playable taming.

### How to add a tameable beast

1. Add `BeastSpec` with `CanBeTamed: true`, companion hauler profile, gift id, HP ratio / kindness counts.
2. Register `HaulerMobilityProfiles` + options if new.
3. Seed via `BuildStarterBeasts` or zone NPC load.
4. Ensure gift path only uses `TryEvaluateTame` (no special-case UI).
5. Add a test mirroring `SacredWindFox_CanBeTamed_WithTreat_WhenNearDefeat` / kindness path.

For **untameable** beasts: set `CanBeTamed: false` and omit companion profile — they stay combat/loot.

---

## 6. Soft vs hard gates / discovery

| Gate | Kind |
| --- | --- |
| Rune soft skill level on known craft list | Soft |
| Practice score &lt; 55 | Soft fail (still small XP) |
| `RequiresDiscovery` inscription / soulforge recipes | Hard hide until discover/teach |
| Prosthetic equip without teach unlock | Hard |
| Stone Lizard / `CanBeTamed: false` | Hard (never companion) |
| Wind Fox near-defeat **or** kindness | Soft paths (either works) |

---

## 7. Tests

`tests/Game.Tests/RuneSoulsmithCompanionTests.cs`:

- `RuneCatalog_StarterKeepAway_IsKnown_AndPracticeDiscoversLinking`
- `SoulsmithRecipes_RequireDiscovery_AndHoundCore_AwakensCompanion`
- `SacredWindFox_CanBeTamed_WithTreat_WhenNearDefeat` (kindness path in loop)
- `StoneLizard_CannotBeTamed`
- `ProstheticEquip_RequiresTeachUnlock`
- `StarterItemCatalog_IncludesRuneAndSoulsmithIds`
