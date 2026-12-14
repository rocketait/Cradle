# Cradle RPG — Sacred Valley Factions, Zones & Teaching (`docs/SACRED_VALLEY.md`)

Deep dive for the **Sacred Valley** early-world horizon landed with PR #15: clans/schools, zone graph + Seven-Year Festival, day/night teacher homes, reputation / single primary affiliation, starts & danger gradient, and NPC teach / discovery gates.

Continuous travel / chunk lattice / mountain rings (PRs **#42–#49**): [CHUNK_WORLD.md](CHUNK_WORLD.md). Admin Valley Map: [ADMIN_MAP.md](ADMIN_MAP.md). Mars LAN: [MARS_PLAYTEST.md](MARS_PLAYTEST.md).

Related overview: [GAME_SYSTEMS.md](GAME_SYSTEMS.md) §1 (aspects) and §4 (world). Madra pool scaling: [MADRA_DENSITY.md](MADRA_DENSITY.md). Runes / soulsmith / taming: [RUNE_SOULSMITH_COMPANIONS.md](RUNE_SOULSMITH_COMPANIONS.md).

Keep Path identity and lesson outlines in catalogs — personal technique resonance stays anti-wiki (`PersonalPathSignature`).

---

## 1. Player-facing intent

- Start as a **Valley clan** (Wei / Li / Kazan), Pure core, with a Path Goal that pulls toward that clan’s aspects as you cycle.
- **One primary affiliation** at a time (clan *or* school). Reputation with others is kept so you can return/switch via join quest or rep grind.
- **Schools are mid-game** — not on character create. Teachers unlock techniques / cycling / Path induction; most lessons are quest- or primer-gated.
- **Difficulty rises** leaving clan hearts → borders → school peaks. Festival grounds are always open (year-round NPC copies OK).

---

## 2. Key types & files

| Area | Path |
| --- | --- |
| Affiliation catalog | `src/Game.Core/Simulation/AffiliationCatalog.cs` |
| Zone graph / danger / festival tiles | `src/Game.Core/Simulation/SacredValleyZoneCatalog.cs` |
| Path network / signs / travelers | `src/Game.Core/Simulation/SacredValleyPathNetworkCatalog.cs` |
| Settlement NPCs / homes | `src/Game.Core/Simulation/SacredValleyNpcCatalog.cs` |
| Reputation + teach unlocks | `src/Game.Core/Simulation/FactionReputationRules.cs` |
| Technique / cycling discovery JSON | `src/Game.Core/Simulation/DiscoveryArts.cs` |
| Teach / gift / schedules | `src/Game.Core/Simulation/TickEngine.Npcs.cs` (`LearnFromNpc`, `OfferGiftToNpc`, day clock) |
| Zone travel / silent membership | `src/Game.Core/Simulation/TickEngine.cs` (`TryTravelToZone`, `StepZoneMembership`) |
| Chunk world placements / edges | `ZonePlacementCatalog.cs`, `ChunkWorldLayer.cs`, `ChunkWorldEditStore.cs` |
| Mountain rings | `SacredValleyMountainRingCatalog.cs` (`ValleyMountainRingsV1Seeded`) |
| Character columns | `PlayerCharacter.ClanId`, `SchoolId`, `FactionReputationJson`, `UnlockedTeachIdsJson`, `DiscoveredTechniqueIdsJson`, `DiscoveredCyclingIdsJson` |
| Create / persistence | `src/Game.Persistence/Repositories/PlayerRepository.cs` (+ write-behind must flush ClanId/SchoolId) |
| Hub | `src/Game.Server/Hubs/GameHub.cs` (`TravelToZone`, NPC learn/talk) |
| Client | HUD travel picker + world clock / night tint (`WorldTimeOfDayHours` on snapshots) |

---

## 3. Affiliations (`AffiliationCatalog`)

### Clans (`AffiliationKind.Clan`)

| Id | Name | Path | Path Goal aspects | Signature technique ids (examples) |
| --- | --- | --- | --- | --- |
| `wei` | Wei Clan | Path of the White Fox | Light 0.55 / Dreams 0.45 | `wei-foxfire-flash`, `wei-whisper-veil`, `wei-white-fox-mirage` |
| `li` | Li Clan | Path of the Serpent Tree | Venom 1.0 | `li-serpents-fang`, `li-toxic-coil`, `li-venom-orb` |
| `kazan` | Kazan Clan | Path of the Mountain's Heart | Earth 1.0 | `kazan-stone-hammer`, `kazan-titans-shell`, … |
| `clanless` | Clanless | Unaligned | (none) | — |

### Schools (`AffiliationKind.School`)

| Id | Name | Peak | Path Goal |
| --- | --- | --- | --- |
| `heavens-glory` | Heaven's Glory | Mount Samara | Light + Heat |
| `golden-sword` | Golden Sword | Mount Venture | Sword |
| `fallen-leaf` | Fallen Leaf | Yoma Mountain | Life |
| `holy-wind` | Holy Wind | The Greatfather | Wind + Light + Dreams |

**Path Goal merge:** clan alone or school alone → that faction’s weights; clan + school → blend **55% clan / 45% school**, then normalize via `CoreAspectMix`. Applied on Path induction (`ApplyAffiliationPathGoalLocked`).

**Signature techniques:** `ResolveSignatureTechniqueIds` feeds `TechniqueCatalog.GetPersonalizedForAspects(..., extraIds)` so affiliation outlines can appear while the core is still Pure. Cast still requires ≥15% matching aspect (climb-first).

### Aspects added with Valley

`Light`, `Dreams`, `Venom`, `Heat` in `AuraAspects` (aliases `Dream`→`Dreams`, `Poison`→`Venom`). Opposites: `Heat`↔`Water` (plus existing Fire/Water, Earth/Wind, Life/Sword). Light/Dreams/Venom have no opposite — Wei Light+Dreams and Heaven’s Glory Light+Heat can mix.

---

## 4. Zones (`SacredValleyZoneCatalog`)

### Zone ids & kinds

| Kind | Examples | Danger mult |
| --- | --- | --- |
| **Basin** | `StartingValley_Center` | 1.0 |
| **Clan** | `SacredValley_Wei`, `_Li`, `_Kazan` | 0.85 |
| **Border** | `SacredValley_Floor`, `_Border_Yoma/Samara/Greatfather/Venture` | 1.25 (Floor uses Border kind) |
| **Festival** | `SacredValley_SevenYearFestival` | 1.05 |
| **School** | `SacredValley_HeavensGlory`, `_GoldenSword`, `_FallenLeaf`, `_HolyWind` | 1.4 |

`GetDangerMultiplier` / `DescribeDangerTier` drive hostile HP/damage scaling in `TickEngine.Npcs` (clan hearts safest).

Travel: clan triangle (Wei/Floor/Li/Kazan) uses the **chunk world layer** — zones sit on one global XY lattice (`ZonePlacementCatalog` / `ChunkWorldLayer`); walking across abutting edges silently updates `ZoneId` with **no XY teleport** (`TickEngine.StepZoneMembership`). Hub `TravelToZone` remains for tests/admin (hard TileStream refresh to zone landmark). Tip-only soft-seam remaps are deprecated. Graph edges still gate hub travel.

**Complex zone shapes:** placements use **local polygons** (not only ±80/±40 rectangles) that **tessellate** — shared EdgeLink seams only, **no interior overlap** (so chunk ownership stays unambiguous). Interstitial black gaps between pads expand to the **nearest-zone midline** (Floor NE/NW to Samara/Venture columns, border/school pads widen to match neighbor width, Festival matches Wei ±80) without invading Wei/Li/Kazan interiors. Impassable borders are **mountain ring** sculpts (`SacredValleyMountainRingCatalog`, flag `ValleyMountainRingsV1Seeded`) with pass notches at walkable EdgeLinks — schools are enclosed bowls with a south exit. Path network **V3** (`SacredValleyPathNetworkV3Seeded`) adds curved reconnect trails through Floor NE/NW lobes and border approaches. Admin Valley Map draws polygon rings.

Home spawn: `ResolveHomeZoneId(clanId, schoolId)` → school peak if set, else clan lands, else center basin.

### Seeding

- `BuildZoneTiles` / `BuildZoneAuraSources` for every zone except the legacy center (already seeded).
- **Wei** uses `BuildWeiVillage` (flag `WeiVillageV5Seeded`).
- **Kazan** uses `BuildKazanVillage` (contiguous Z=0 terrace dugouts/plaza, west adit `StairsEast` into Z=-1 undercroft gallery / forge / Heartstone) + `BuildKazanVillagePads` (one flat surface pad, mountain plateau over the mine — not slope-cut halls; flag `KazanVillageV3Seeded`) — does not reseed Wei/Li.
- **Li** uses `BuildLiVillage` + `BuildLiVillagePads` (`LiVillageV2Seeded`) — walled town, open south-gate tunnel, door-anchored cottages/halls; wall tile Z matched to perimeter pads; does not reseed Wei/Kazan.
- Other clan/school zones also get cottage floors via `SacredValleyNpcCatalog.BuildSettlementHomes`.
- **Path network** (`SacredValleyPathNetworkCatalog`, flags `SacredValleyPathNetworkV1Seeded` / `V2` / `SacredValleyPathNetworkV3Seeded`): additive StoneFloor corridors (~5 chunks / `CorridorReach=80`) + `Signpost` props linking Wei ↔ Li ↔ Kazan via Floor triangle, clan→school approaches, Festival procession stubs; **V3** curved reconnect trails through Floor NE/NW lobes and border approaches. Roads are navigation only — **zone crossing is silent EdgeLink membership** on the chunk lattice (no tip teleport). Sparse roadside flora; traveling NPCs + path wildlife (harder on borders; not all beasts tameable). Clears natural props only on corridor XY (Wei stays net-conscious — 1-wide spokes, no full forest reseed).
- **Mountain rings** (`SacredValleyMountainRingCatalog`, `ValleyMountainRingsV1Seeded`): sculpted impassable perimeter ridges with pass notches at walkable EdgeLinks.
- Seed once behind the usual starter flags; SQL remains authoritative after.

### Seven-Year Festival (`SacredValley_SevenYearFestival`)

- **Kind = Festival**, `AffiliationId = null`, connected to **Wei** and **Floor**.
- Circular white Orus-wood arena (`BuildFestivalArenaTiles`): wood floor/wall ring, cardinal gates, Wei/Li/Kazan seating banks, raised four-school gallery north, stone gathering plaza south, staff cottages west.
- Aura: Orus arena Light/Dreams, plaza Force/Light, school gallery halo.
- **Not** the half-year Spiritual Origin test ceremony (future). Grounds stay open year-round; festival NPCs include host/steward/veilwright plus **year-round Wei teacher/crafter duplicates** for join/lesson quests.

---

## 5. Starts & create rules

- Create clans: **Wei / Li / Kazan only** (`StartingClanIds`). Schools rejected at create.
- Blank / clanless request rolls Wei-weighted (`StartingClanWeights` 70/15/15).
- Core stays **Pure**; Path Goal JSON is set from affiliation.
- Starting zone = clan lands (Wei → `SacredValley_Wei`, etc.).
- Starting reputation seeds join threshold for the home clan when created via `PlayerRepository`.

**Family hospitality + Bowl of Madra (starter onboarding):**

- Free food/water chests in clan cottages (`SacredValleyNpcCatalog.BuildHospitalityChests`, seed flag `ClanHospitalityChestsSeeded`): Wei (Kelsa north cottage), Li, Kazan. Trail bread, stew, Orus fruit, spirit water, herbal tea — hospitality only, not a craft-station bypass.
- Family villagers offer **Bowl of Madra** (`QuestKinds.Reveal`): `wei-madra-bowl` / `li-madra-bowl` / `kazan-madra-bowl`. Turn-in dips hands; `MadraBowlReveal` reads `ResonanceSeed` (same seed as `PersonalPathSignature`) → Striker / Enforcer / Forger / Ruler / Unsouled.
- After reveal, **type lines** soft-gate on that result (`path-striker-line`, `path-enforcer-line`, `path-forger-line`, `path-ruler-line`, `path-unsouled-line`) and unlock Pure starter techniques + clan join (`wei-join-fox-favor` / `li-join-serpent-gift` / `kazan-join-ore-tithe` after any type line).
- Kazan follow-ups: `kazan-lesson-stone-hammer` (Mountain's Heart Primer → Heartstone Elder Brann after Ore Tithe) and flavor `kazan-sort-ore` (Cousin Tam). Brann also lists Pure starters for gated `LearnFromNpc` after unlocks.
- **Li path extras:** `li-lesson-serpents-fang` (after Serpent Gift; deliver `serpent-tree-primer` from `LiSerpentPrimerSeeded` stash) and flavor `li-gather-fiber` (Cousin Rens). Markuth teaches Pure starters + Venom signatures.

Client: no school dropdown on create; Wei recommended.

---

## 6. Reputation & primary affiliation (`FactionReputationRules`)

| Constant / field | Role |
| --- | --- |
| `FactionReputationJson` | `{ "wei": 25, "heavens-glory": 12, … }` camelCase map |
| `JoinReputationThreshold` | **25** — enough standing to induct without join quest |
| `SwitchBonusToFormer` | **+5** rep to former primary when switching |
| `UnlockedTeachIdsJson` | String id list gating specific technique/cycling lessons (and prosthetic body slots — see soulsmith doc) |

**Join / switch (`CanJoin` / `TrySetPrimaryFaction`):**

1. Completed a quest with `UnlocksFactionJoinId` matching the faction, **or**
2. Reputation ≥ 25 with that faction.

School as primary → `ClanId = clanless`, `SchoolId = school`. Clan as primary → clears school. Always **one** primary (`GetPrimaryFactionId`: school wins if set, else clan).

Induction via `LearnFromNpc` teach kinds `ClanPath` / `SchoolPath`.

---

## 7. Teachers, schedules, discovery

### Catalog (`SacredValleyNpcCatalog`)

Per clan/school zone (pattern):

- **CrafterTeacher** — recipe ids (soft hints; discovery via `LearnFromNpc` → `CraftRecipeCatalog.TryMarkDiscovered`).
- **SacredArtsTeacher** — technique ids, cycling method ids, optional `TeachClanId` / `TeachSchoolId`, join/lesson quest ids.
- **Villager** — flavor; no teach list.

Festival staff + Wei teacher/crafter copies live on the Festival zone.

Stable GUIDs in the `a2xxxxxx` range (starter valley beasts/NPCs stay `a1xxxxxx`).

### Day / night

- `TickEngine` advances `WorldTimeOfDayHours` (~**20 real minutes** per in-game day). Snapshots expose the clock for HUD + night tint; admins can set time.
- Schedules: **Teach** (or work) by day at teach/work waypoints; **Sleep** at `HomeX/Y` at night. Sleep duty **walks home** before resting (do not skip movement).
- Guards keep night patrol; vermin stay hostile. Learning while Sleep fails (“asleep — return after dawn”).

Cottage tiles: `BuildSettlementHomes` / `BuildFestivalHomes`.

### `LearnFromNpc` teach kinds

| Kind | Effect | Soft / hard gates |
| --- | --- | --- |
| `Recipe` | Mark craft recipe discovered | Must be on NPC’s teach list |
| `Technique` | `DiscoveryArts.TryDiscoverTechnique` | Needs `UnlockedTeachIdsJson` entry **or** fee (`TeachFeeScales`) |
| `Cycling` | `DiscoveryArts.TryDiscoverCycling` | Same unlock/fee pattern; Balanced always known |
| `ClanPath` / `SchoolPath` | `TrySetPrimaryFaction` + Path Goal | Join quest **or** rep ≥ 25 |

Anti-wiki: teachers give **outlines**; `PersonalPathSignature` still owns the true weave. Cycling picker filters to known (+ Focus); admins see full lists.

Quest examples (ids): `wei-madra-bowl`, `path-striker-line`, `path-unsouled-line`, `wei-join-fox-favor`, `wei-lesson-foxfire`, `li-madra-bowl`, `li-join-serpent-gift`, `li-lesson-serpents-fang`, `li-gather-fiber`, `kazan-madra-bowl`, `kazan-join-ore-tithe`, `kazan-lesson-stone-hammer`, `kazan-sort-ore`, `glory-join-glass-offering`, …

---

## 8. How to extend (without rewriting core)

### New clan or school

1. Add `AffiliationDefinition` in `AffiliationCatalog` (Path Goal weights + signature technique ids).
2. Add matching signature blueprints in `TechniqueCatalog`.
3. Add zone row(s) in `SacredValleyZoneCatalog` with `ConnectedZoneIds` edges + aura aspects.
4. Add settlement teachers in `SacredValleyNpcCatalog` (+ home tiles).
5. Add join quest(s) with `UnlocksFactionJoinId` in `QuestCatalog` if using quest induction.
6. Cover in `tests/Game.Tests/SacredValleyFactionsTests.cs`.

### New zone only

Add `SacredValleyZoneDefinition`, ensure `SeedableZones` picks it up, wire connections, optionally NPCs. Prefer Kind-based danger (don’t hardcode multipliers elsewhere).

### New teachable lesson

Add technique/cycling id to the teacher’s lists; gate with a lesson quest that calls `FactionReputationRules.TryAddTeachUnlock` (or set fee). Persist discovery only through `DiscoveryArts` / craft discovery helpers.

### Do not

- Put schools on create UI.
- Expose full technique lists to non-admins.
- Spawn Pure world aura in zone landmarks (`AuraAspects.IsValidWorldAura`).

---

## 9. Tests

| File | Covers |
| --- | --- |
| `tests/Game.Tests/SacredValleyFactionsTests.cs` | Affiliations, aspects/aliases, Path Goals, zone graph, Festival arena, teacher sleep-home walk, join/tech gates, Wei-weighted starts, danger gradient, primary switch, persistence of ClanId/SchoolId |
| `tests/Game.Tests/PersistenceTests.cs` | FactionReputationJson round-trip; Wei home zone on create |

---

## 10. Path network attach points (visual → continuous edges)

Within-zone roads run to corridor tips (`CorridorReach` / `StubReach`) so stone paths meet abutting zone edges in global space. Phase 1 clan triangle (frozen): Floor at global origin; Wei origin `(0,160)`; Li `(0,-160)` with Y flip; Kazan `(-160,0)`. Phase 3 rest-of-Valley stub pads (`StubLocalReach=40`): Samara/Yoma east/west of Wei; Greatfather south of Li; Venture north-west of Kazan; schools beyond their borders; Festival north of Wei; Center east of Floor. Crossing is allowed **anywhere along** recorded `EdgeLink` abutments (not tip portals). Edge heights are baked across clan + stub seams. Floor↔Festival and Li↔Venture stay graph/hub-connected (too far for one stub pad). Hub/admin `TravelToZone` still hard-replaces geometry. Admin **Valley Map** (`/admin/map`) shows all placements + edge links and Phase-4 edit tools (nudge origins/edges, paint walkable vs blocked, Δh bake preview/heatmap, teleport-to-edge). Overrides persist under `ServerConfigs` `ChunkWorld:*`. The HUD travel dropdown stays hidden — follow the stone roads.

| Zone | Key roads | Handoff tips | Signs / travelers |
| --- | --- | --- | --- |
| Wei | N Festival; S Floor; E Samara; W Yoma (1-wide) | `(0,±80)`, `(±80,0)` | Gate + tip signs; Peddler Nira |
| Li | S gate → Floor; N Greatfather; W Venture | `(0,±80)`, `(-80,0)` | Gate + tip signs; Runner Solla |
| Kazan | N Venture; E Floor; short S spur | `(0,80)`, `(80,0)` | Adit/Venture + tip signs; Hauler Gorr |
| Floor | Cardinal triangle Wei/Li/Kazan + NE Festival spur | `(0,±80)`, `(-80,0)`, `(40,40)` | Hub + tip signs; Courier Hesh |
| Festival | East Wei + south Floor | `(40,0)`, `(0,-40)` | Herald Venn |
| Borders / schools | Cardinal approaches to gates | Border/school destination signs |

Inspect a `Signpost` for destination text (catalog + client `PATH_SIGN_LABELS`).

## 11. Known follow-ups (not implemented)

- **Floor↔Festival** and **Li↔Venture** physical EdgeLinks (still graph/hub stubs — pads too far for one abutment). See [CHUNK_WORLD.md](CHUNK_WORLD.md) §4.
- On-map portal props (travel UI graph only today).
- Empire / wilds beyond Valley ceiling.
- Richer per-zone flora/containers.
- Spiritual Origin half-year ceremony (separate from Festival zone).
- Cross-zone NPC travel (travelers currently patrol within one zone).
- Admin map: create new EdgeLinks from UI; drag-on-canvas (phone uses ±1 nudges).
