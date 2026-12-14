# Cradle RPG — Project Status & Roadmap (`docs/ROADMAP.md`)

Tracks what has been built so far, known intentional placeholders/tech debt, and logical next milestones.

---

## Completed Milestones

1. **Build 1 — Lobby, Heartbeat, Auth Split & SQL Project:**
   - Decoupled 6-project solution (`Game.Core`, `Game.Persistence`, `Game.Database`, `Game.Server`, `Game.WebClient`, `Game.Tests`).
   - Write-behind character persistence with optimistic concurrency (`Version`), unique account/character name indexes, SQL-backed `Account.IsAdmin`, dedicated `/admin` console, and `Game.Database.dacpac`.
2. **Build 2 — Authoritative Movement, Spatial Grid & Mobile Controls:**
   - 30 TPS configurable `TickEngine` + `SpatialGrid` chunking, multiplayer interpolation, mobile touch joystick, and live ping/jitter/drop network health monitor.
3. **Build 3 — Sacred Arts Cultivation & Multi-Core System:**
   - Single continuous `CoreDensity` scale, Madra fullness/overcharge/negative deficit, Channel Strain & Channel Burn, per-character stats, multi-core splitting (40/40), mixed aspect cores with Pure watering-down, Path Goals (target ratios), 7 cycling techniques, and depletable/regenerating SQL-backed Vital Aura (no Pure world aura).
4. **Paper Doll Cycling & Sacred Arts Technique Crafting:**
   - Interactive Character Paper Doll circulatory mini-game (Pressure, Breath rhythm, **Flip** CW/CCW or path-order reverse in Techniques mode, Expand/Contract).
   - 4 Sacred Arts pillars (Striker, Enforcer, Forger, Ruler) with aspect blueprints, arc-length path resampling, `PersonalPathSignature` offsets, Ruler ambient aura validation, and per-core skill binding.
   - `TechniqueEffectCatalog` (Enforcer flavors, Life heal/Wither/Vital Overflow, Condensed Stone, Phantom Hands); `HaulerMobility` profiles (Cart / PackMule / Phantom Hands / Climbing Ram reserved).
   - Ephemeral world fields (Burn/Puddle caps/TTL; creator takes hazard DoT; resist quench on stone/terrain + fuel on wood; bucket + Water extinguish; Storm/Portal promote reserved).
   - Admin split: `/admin` settings vs `/admin/players` accounts/sessions vs `/admin/npcs` NPC/monster tools. Deep dive: `docs/SACRED_ARTS_EFFECTS.md`. Blink/leap still next.
5. **3D `(X, Y, Z)` World, Rolling Terrain & In-World Tools:**
   - Multi-elevation walls, floors, railings, and continuous stair ramps; sculpted rolling terrain vertex heightmap; relative-Z Vital Aura; roof/overhang ghosting; toggleable Copper Sight; in-world Inspect card; live Admin Build & Terrain Sculpt brushes.
6. **Health, Density-Scaled Combat, Destructible World & SQL Tuning Presets:**
   - Player/wall/terrain health, elemental weaknesses/resistances, continuous core-density combat scaling, terrain blast cratering, 22 SQL-backed live tuning knobs, and stateful SQL-saved presets.
7. **Multi-Container Inventory, Drop/Place & Dynamic Item Vital Aura:**
   - Hands, Pockets, Backpack, Soulspace (private/stage- & burn-gated), WorldChest, Cart, PackAnimal (Follow/Park), and zero-migration `GroundItem` props.
   - Mobile-first `100dvh` inventory sheet, 2.5D prop art, Inspect Pick Up, and live dynamic Vital Aura radiated by placed items.
8. **Weapons & Tools with Item Actions:**
   - SQL `ItemDefinitions.ActionsJson` drives Attack / Dig / Flatten / Raise / Mine (`UseItemAction`).
   - Starter catalog: Forged Iron Sword, Ironwood Spear, Iron Shovel, Quarry Pickaxe.
9. **Paper Doll Equipment Slots:**
   - SQL `ItemDefinitions.EquipSlot` + personal `Equipment` container; Character page slots equip/swap/unequip (`EquipItem` / `UnequipItem`).
   - Item abilities only work while equipped and appear on the 1–8 hotbar after bound techniques.
10. **Iron Hammer & Timed Repair:**
   - Equipped `Iron Hammer` exposes a Repair hotbar ability; repairs take ~2.2s and spend Cut Wood / Rough Stone on completion.
11. **Player Terrain Dirt & Hammer Building:**
   - Shovel Dig/Raise/Flatten transfer Dirt (carts/pack first); hammer Build mode places stone/wood structures with materials in reach.
12. **Wurm-style Trade Skills Tree:**
   - Data-driven `SkillCatalog` + `PlayerSkills` SQL progress; parent/child XP; Speed/Yield/Quality effects; soft gates + hidden hard gates; admin Skills & Loot tuning; Skills page (`K`).
13. **Per-Skill Tuning, Celebrations & Shared Labor Timers:**
   - Admin Per-Skill Tuning (`SkillTune:*`); HUD celebrations for skill level-ups / technique mastery / breakthrough; Dig/Flatten/Raise/Build use the same reach-cancel cast bar as Repair (skill-scaled). Extension guide: `docs/ITEMS_AND_SKILLS.md`.
14. **Generic Inventory Access façade:**
   - `IInventoryAccess` (`Count` / `Has` / `FindStack` / `TrySpend` / `TryDeposit`) with bags → hitching hauler → reach piles; repair/dig/build/loot hooked up. Guide: `docs/INVENTORY_ACCESS.md`.
15. **Mundane Crafting (v1 stations + Craft book):**
   - `CraftRecipeCatalog` combine/process recipes with soft skill gates, item-aware visibility, and `RequiresDiscovery` hiding.
   - World `Workbench` / `Sawmill` / `Forge` stations (seeded once); most recipes hard-require a station; cordage is the hand-craft exception with station bonuses.
   - Hub `CraftRecipe` → pending Craft cast → `IInventoryAccess` spend/deposit + Carpentry/Blacksmithing XP. UI: Craft (R). Condensed Stone never a mundane input. Playtest feedstock (Cut Wood / Fiber / Scrap / Planks) in the Valley Supply Chest.
16. **Farm tools, compost kitchen, aura flora & sacred-beast foundation:**
   - Axe / hoe / sickle / scythe / butchering knife with Chop/Till/Harvest/Butcher actions; preferred-tool yield bonuses.
   - Compost → stew / herb tonic (Cooking + Alchemy skill stubs); Hunting for butcher.
   - `AuraTree` / `SacredAuraTree` + `SacredBeastRules` Madra-exposure ascent path for future wildlife.
17. **Valley craft expansion (livestock, ranged, cooking loop, hunger/thirst):**
   - Domestic livestock as PackAnimal hauler profiles + Lead Rope / Hitch Post; aura-touched animal variants.
   - Pierce damage + Bows skill; hunting bow / crossbow / throwing knife.
   - Trapping / Riding / Tailoring tools + recipes; cooking pot loop (stew/bread/tea/rations) restoring Hunger/Thirst.
   - Aspect flora variants (Fire/Water/Wind/Earth/Sword); climb-first Hunger/Thirst bars + soft move penalty.
18. **Sacred Valley factions, madra density, runes & soulsmith (PR #15):**
   - Clans Wei/Li/Kazan + four mountain schools; zone graph, Seven-Year Festival, day/night teacher homes, reputation / single primary Path, `LearnFromNpc` discovery. Docs: `docs/SACRED_VALLEY.md`.
   - Climb-first `MadraDensityRules` (pool = density×madra; cast cost / duration / range; large Ruler Copper gate). Docs: `docs/MADRA_DENSITY.md`.
   - Flat Runes (U), soulsmith forms/gems/linking → tools/prosthetics/hound; selective Wind Fox taming (Stone Lizard not tameable). Docs: `docs/RUNE_SOULSMITH_COMPANIONS.md`.
19. **World-state networking & net logs (PRs #20–#28):**
   - Send cadence, capped TileStream, keep-until-replace, High/Mid/Low budgets, client Log → `logs/net-client/`, flora no-restream, dirty tile patches. Docs: `docs/NETWORKING_AND_NETLOGS.md`.
20. **Sacred Valley continuous travel & chunk world (PRs #42–#49, tip `05a2a94`):**
   - #42 continuous tip travel → #43 soft seams (playtested worse) → **#44** global chunk lattice + silent EdgeLinks + height bake + `/admin/map` v1 (soft seams deleted).
   - #45 rest-of-Valley stub pads; #46 admin edge edit tools (`ChunkWorld:*`); #47 complex polygons + mountain rings + path V3; #48 no-overlap tessellation; #49 nearest-gap midline fill.
   - Docs: `docs/CHUNK_WORLD.md`, `docs/ADMIN_MAP.md`, `docs/MARS_PLAYTEST.md`, `docs/SACRED_VALLEY.md`.

---

## Known Placeholders & Cleanup Notes

- **Passwordless Auth (Intentional for Dev):** Login currently uses `DisplayName` only, and `/api/admin/*` verifies `Account.IsAdmin` via the `X-Account-Id` header through a single endpoint filter in `src/Game.Server/Program.cs` (lines ~350–373) ready to be swapped to JWT / password auth later.
- **Advancement Stage Rules:** `CoreDensityScale` and `CombatRules` already support Foundation through Gold, while `IStageRuleSet` / breakthrough logic currently implements Foundation -> Copper (`FoundationRuleSet.cs`). Iron Body, Jade Spirit Sense, and Gold Remnant/Contract mechanics are future stages.
- **Git Remote:** Remote may exist for review; do not push unless the owner asks.

---

## Planned Next Systems (Candidate Priorities)

1. **Equipment Item Stats:**
   - Equipped gear (`Sacred Artist Robes`, rings, amulets, etc.) affecting defense, movement, and Madra channeling; more Head/Amulet/Ring/Boots items in the SQL catalog.
2. **NPCs, Remnants, Sacred Beasts & Loot Drops:**
   - Server-driven AI entities in `TickEngine` with patrol/aggro/Sacred Arts casts, inspectable status, and loot drops spawning `GroundItem`s or chests.
3. **Interactive Container Theft, Locking & Player Trading:**
   - Leveraging `InventoryContainer.IsStealable` and `IsPrivate` (protecting Soulspace while allowing looting/trading on chests, carts, packs, or defeated foes).
4. **Iron & Jade Stage Advancement (`IStageRuleSet`):**
   - Distinct Iron Body quests/bonuses, Jade spiritual sense range/detection, and multi-stage breakthrough trials.
5. **Multi-Zone Travel & Persistence:**
   - Sacred Valley clan/school/border/Festival zones + chunk-world silent edges + `TravelToZone` hub graph are live (see `docs/SACRED_VALLEY.md`, `docs/CHUNK_WORLD.md`). Still missing: physical **Floor↔Festival** / **Li↔Venture** EdgeLinks (stubs), on-map portal props, empire/wilds horizons beyond the Valley ceiling, and richer per-zone flora/containers.
6. **Production Auth (Passwords / Tokens):**
   - Replace display-name login and `X-Account-Id` admin header with hashed passwords + signed session cookies/JWT.
