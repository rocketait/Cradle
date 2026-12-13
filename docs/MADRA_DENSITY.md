# Cradle RPG — Madra Density Pool & Technique Scaling (`docs/MADRA_DENSITY.md`)

Deep dive for climb-first **madra density** scaling landed with PR #15: effective pool = density × madra, display-bar cast costs, large Ruler density gates, and duration/range stage scaling.

Does **not** rewrite Sacred Arts effect formulas — damage still uses `CombatRules.ComputeDensityDamageMultiplier`. Effect flavors live in [SACRED_ARTS_EFFECTS.md](SACRED_ARTS_EFFECTS.md). Overview: [GAME_SYSTEMS.md](GAME_SYSTEMS.md) §1 / §3.

---

## 1. Player-facing intent

- **Foundation feels cast-starved:** a full Madra bar supports ~1–2 default Striker casts.
- **Denser cores spend less of the visible bar** per cast (each Madra point is “worth” more).
- **Forged constructs and Enforcer/Ruler durations** are brief at Foundation and grow toward Jade/Gold.
- **Large Ruler domains** stay locked until Copper-breakpoint density — climb-first ceiling fantasy.

Display `Madra` / `MadraMax` on the character stay as authored; density changes *effective* power and spend, not the bar number itself.

---

## 2. Key types & files

| Area | Path |
| --- | --- |
| Rules table + API | `src/Game.Core/Models/MadraDensityRules.cs` |
| Pool factor source | `CoreDensityScale.ToDensityRating` (same curve as aura comparisons) |
| Cast / duration / range wiring | `src/Game.Core/Simulation/TickEngine.cs` (`TryCastTechnique`, hotbar snapshot costs, Forger/Enforcer/Ruler/Phantom Hands, Striker range) |
| Damage (unchanged path) | `CombatRules.ComputeDensityDamageMultiplier` |
| Tests | `tests/Game.Tests/MadraDensityRulesTests.cs` (+ cast/deficit/technique fixtures adjusted for density costs) |

---

## 3. Stage table (`MadraDensityRules.StageTable`)

Data-driven rows (`StageDensityRow`). Interpolate between floors by `CoreDensity`.

| Stage | Density floor | Pool factor at floor | Forger duration @ floor (for 16s Copper-anchor base) | Range scale @ floor |
| --- | --- | --- | --- | --- |
| Foundation | 0 | ~0.60 | ~1s | 0.85 |
| Copper | 100 | ~1.25 | **16s** (`ForgerAnchorSeconds`) | 1.15 |
| Iron | 200 | (from `ToDensityRating`) | ~32s | 1.45 |
| Jade | 300 | (from `ToDensityRating`) | ~60s | 1.85 |
| Gold | 400 | (from `ToDensityRating`) | ~75s | 2.15 |

Constants:

- `CastCostIntensity = 2.0` — multiplies authored `MadraCost` before ÷ pool factor.
- `LargeRulerMadraCostThreshold = 18` **or** `Power ≥ 1.05` → large Ruler.
- `LargeRulerMinCoreDensity = CopperBreakpoint` (100).

---

## 4. Formulas

### Effective pool

```text
poolFactor = CoreDensityScale.ToDensityRating(coreDensity)
effectiveMadra = madraAmount × poolFactor
```

### Display-bar cast spend

```text
displayCost = (authoredMadraCost × CastCostIntensity × mastery × tuning × skill)
              / max(0.05, poolFactor)
```

Hotbar snapshots use `ResolveDisplayMadraCost` so the client shows density-resolved costs.

### Duration / range

```text
durationScale = Interpolate(ForgerDurationSecondsAtFloor) / ForgerAnchorSeconds
rangeScale    = Interpolate(RangeScaleAtFloor)

ScaleDurationSeconds(base, density) = base × durationScale
ScaleRange(base, density)           = base × rangeScale
```

Applied in cast paths for Enforcer buffs, Forger constructs (incl. Phantom Hands TTL), Ruler domains, and Striker/Ruler range/radius.

### Large Ruler gate

`MeetsTechniqueDensityGate` fails Foundation (and below Copper) when `IsLargeRulerTechnique` is true. Smaller Rulers / other pillars still cast at Foundation if Madra and aspects allow.

### Damage

Left on existing combat density multiplier — do not duplicate stage damage tables inside `MadraDensityRules`.

---

## 5. How to extend

1. **Retune stages** — edit `StageTable` / constants in `MadraDensityRules` only; keep call sites on the Resolve/Scale helpers.
2. **New cast path** — spend via `ResolveDisplayMadraCost`; scale time/space via `ScaleDurationSeconds` / `ScaleRange`; gate large domains with `MeetsTechniqueDensityGate`.
3. **Do not** change displayed `MadraMax` to encode density — pool factor is the lever.
4. Add/adjust cases in `MadraDensityRulesTests` (Foundation cast count, cost monotonicity, Ruler gate, Forger duration band).

---

## 6. Soft vs hard gates

| Gate | Kind | Behavior |
| --- | --- | --- |
| Display cost intensity | Soft | Foundation can cast, but the bar empties fast |
| Duration / range scales | Soft | Effects still work; feel weak until Copper+ |
| Large Ruler density | Hard | Cast rejected until `CoreDensity ≥ 100` |

---

## 7. Tests

`tests/Game.Tests/MadraDensityRulesTests.cs`:

- `EffectiveMadra_IsDensityTimesMadra_UsingAuraPoolFactor`
- `DisplayCastCost_FoundationStriker_AllowsOnlyOneOrTwoCastsFromFullBar`
- `DisplayCastCost_DropsAsDensityClimbs`
- `LargeRuler_IsGatedUntilCopperDensity`
- `ForgerDuration_ScalesFromAboutOneSecondAtFoundationToAboutOneMinuteAtJade`
- Plus TickEngine cast integration cases in the same file / related technique tests
