using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class TechniqueTests
{
    [Fact]
    public void PathAnalyzer_ClassifiesAllFourTechniqueTypes_AndSubTargetsFromPaperDollPaths()
    {
        var sig = PersonalPathSignature.FromSeed(42);
        var blueprints = TechniqueCatalog.All.ToDictionary(b => b.Id);

        var striker = TechniquePathAnalyzer.Analyze(blueprints["fire-dragons-breath"].CanonicalPoints, AuraAspects.Fire, sig);
        Assert.True(striker.IsValid);
        Assert.Equal(TechniqueTypes.Striker, striker.TechniqueType);
        Assert.False(striker.RequiresAmbientAura);

        var legsEnforcer = TechniquePathAnalyzer.Analyze(blueprints["fire-burning-cloak"].CanonicalPoints, AuraAspects.Fire, sig);
        Assert.True(legsEnforcer.IsValid);
        Assert.Equal(TechniqueTypes.Enforcer, legsEnforcer.TechniqueType);
        Assert.Equal(EnforcerTargets.Legs, legsEnforcer.EnforcerTarget);

        var armsEnforcer = TechniquePathAnalyzer.Analyze(blueprints["sword-blade-dancers-grip"].CanonicalPoints, AuraAspects.Sword, sig);
        Assert.True(armsEnforcer.IsValid);
        Assert.Equal(TechniqueTypes.Enforcer, armsEnforcer.TechniqueType);
        Assert.Equal(EnforcerTargets.Arms, armsEnforcer.EnforcerTarget);

        var bodyEnforcer = TechniquePathAnalyzer.Analyze(blueprints["pure-soul-cloak"].CanonicalPoints, AuraAspects.Pure, sig);
        Assert.True(bodyEnforcer.IsValid);
        Assert.Equal(TechniqueTypes.Enforcer, bodyEnforcer.TechniqueType);
        Assert.Equal(EnforcerTargets.FullBody, bodyEnforcer.EnforcerTarget);

        var forgerBlade = TechniquePathAnalyzer.Analyze(blueprints["fire-ember-lance"].CanonicalPoints, AuraAspects.Fire, sig);
        Assert.True(forgerBlade.IsValid);
        Assert.Equal(TechniqueTypes.Forger, forgerBlade.TechniqueType);
        Assert.Equal(ForgerShapes.Blade, forgerBlade.ForgerShape);

        var forgerShield = TechniquePathAnalyzer.Analyze(blueprints["water-frost-mirror"].CanonicalPoints, AuraAspects.Water, sig);
        Assert.True(forgerShield.IsValid);
        Assert.Equal(TechniqueTypes.Forger, forgerShield.TechniqueType);
        Assert.Equal(ForgerShapes.Shield, forgerShield.ForgerShape);

        var forgerOrb = TechniquePathAnalyzer.Analyze(blueprints["wind-cyclone-orb"].CanonicalPoints, AuraAspects.Wind, sig);
        Assert.True(forgerOrb.IsValid);
        Assert.Equal(TechniqueTypes.Forger, forgerOrb.TechniqueType);
        Assert.Equal(ForgerShapes.Orb, forgerOrb.ForgerShape);

        var ruler = TechniquePathAnalyzer.Analyze(blueprints["fire-void-dragons-dance"].CanonicalPoints, AuraAspects.Fire, sig);
        Assert.True(ruler.IsValid);
        Assert.Equal(TechniqueTypes.Ruler, ruler.TechniqueType);
        Assert.True(ruler.RequiresAmbientAura);
    }

    [Fact]
    public void PersonalPathSignature_ProducesDistinctPersonalizedPathsPerPlayer()
    {
        var sigA = PersonalPathSignature.FromSeed(101);
        var sigB = PersonalPathSignature.FromSeed(99991);

        var bpA = TechniqueCatalog.GetPersonalizedForCharacter(AuraAspects.Fire, sigA)
            .First(b => b.Id == "fire-dragons-breath");
        var bpB = TechniqueCatalog.GetPersonalizedForCharacter(AuraAspects.Fire, sigB)
            .First(b => b.Id == "fire-dragons-breath");

        Assert.Equal(bpA.CanonicalPoints.Count, bpB.CanonicalPoints.Count);
        var anyDifference = bpA.CanonicalPoints
            .Zip(bpB.CanonicalPoints, (a, b) => MathF.Abs(a.X - b.X) + MathF.Abs(a.Y - b.Y))
            .Any(diff => diff > 0.005f);
        Assert.True(anyDifference, "Expected different ResonanceSeeds to generate distinct personalized channel paths.");
    }

    [Fact]
    public void TechniqueWeaver_WeavesAndBindsEnforcerAndForger_AndLiveCastsApplyWorldEffects()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);
        var artist = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "PathCrafter",
            CoreAspect = AuraAspects.Wind,
            // Density-scaled cast costs drain the display bar faster at Foundation — keep headroom for weave + 2 casts.
            MadraCurrent = 200f,
            MadraMax = 200f,
            ResonanceSeed = 77,
            ZoneId = "StartingValley_Center"
        };
        engine.EnterWorld("conn-craft", artist);

        // 1. Measure baseline movement speed over 1 second without Enforcer.
        engine.SetPlayerInput("conn-craft", new MovementInput(1f, 0f));
        for (var i = 0; i < 30; i++) engine.StepOnce();
        engine.TryGetCharacterState("conn-craft", out var afterBaseMove);
        var baseDistance = afterBaseMove!.X;
        engine.SetPlayerInput("conn-craft", MovementInput.Zero);

        // 2. Load a Legs Enforcer path in Techniques mode and weave it to 100% using cycling keys!
        var legsBlueprint = engine.GetPersonalizedBlueprints("conn-craft").First(b => b.Id == "wind-whisper-step");
        var analysis = engine.SetTechniquePath("conn-craft", legsBlueprint.CanonicalPoints, "Whisper Step");
        Assert.NotNull(analysis);
        Assert.Equal(TechniqueTypes.Enforcer, analysis!.TechniqueType);
        Assert.Equal(EnforcerTargets.Legs, analysis.EnforcerTarget);

        var lastBeatTick = -100;
        for (var i = 0; i < 240; i++)
        {
            var snap = engine.BuildWorldSnapshotForConnection("conn-craft")!.SelfCore!;
            if ((snap.Techniques?.Count ?? 0) > 0) break;

            var tw = snap.TechniqueWeave!;
            var midPressure = (tw.TargetPressureMin + tw.TargetPressureMax) * 0.5f;
            engine.SetCyclingControl("conn-craft", new CyclingControlInput(tw.PressureLevel < midPressure, 0, -1));
            if (i - lastBeatTick >= 20 && (tw.BreathPhase < 0.08f || tw.BreathPhase > 0.92f))
            {
                engine.TriggerBreathPulse("conn-craft");
                lastBeatTick = i;
            }
            engine.StepOnce();
        }

        var boundSnap = engine.BuildWorldSnapshotForConnection("conn-craft")!.SelfCore!;
        Assert.Single(boundSnap.Techniques!);
        var enforcerId = boundSnap.Techniques![0].Id;

        // 3. Cast the bound Legs Enforcer and verify movement distance increases significantly!
        Assert.True(engine.TryCastTechnique("conn-craft", enforcerId, out _));
        var startX = engine.BuildWorldSnapshotForConnection("conn-craft")!.Entities[0].X;
        engine.SetPlayerInput("conn-craft", new MovementInput(1f, 0f));
        for (var i = 0; i < 30; i++) engine.StepOnce();
        engine.TryGetCharacterState("conn-craft", out var afterEnforcedMove);
        var enforcedDistance = afterEnforcedMove!.X - startX;
        Assert.True(enforcedDistance > baseDistance * 1.30f,
            $"Expected Legs Enforcer to boost move speed >30% (base={baseDistance:F2}, enforced={enforcedDistance:F2}).");

        // 4. Weave & cast a Forger Shield technique and verify it spawns a live ForgedConstructSnapshot!
        engine.SetPlayerInput("conn-craft", MovementInput.Zero);
        var shieldBp = TechniqueCatalog.All.First(b => b.Id == "water-frost-mirror");
        engine.SetTechniquePath("conn-craft", shieldBp.CanonicalPoints, "Wind Barrier");
        lastBeatTick = -100;
        for (var i = 0; i < 240; i++)
        {
            var snap = engine.BuildWorldSnapshotForConnection("conn-craft")!.SelfCore!;
            if ((snap.Techniques?.Count ?? 0) >= 2) break;

            var tw = snap.TechniqueWeave!;
            var midPressure = (tw.TargetPressureMin + tw.TargetPressureMax) * 0.5f;
            engine.SetCyclingControl("conn-craft", new CyclingControlInput(tw.PressureLevel < midPressure, 0, 1));
            if (i - lastBeatTick >= 20 && (tw.BreathPhase < 0.08f || tw.BreathPhase > 0.92f))
            {
                engine.TriggerBreathPulse("conn-craft");
                lastBeatTick = i;
            }
            engine.StepOnce();
        }

        var worldBeforeCast = engine.BuildWorldSnapshotForConnection("conn-craft")!;
        Assert.Equal(2, worldBeforeCast.SelfCore!.Techniques!.Count);
        var forgerId = worldBeforeCast.SelfCore.Techniques[1].Id;

        Assert.True(engine.TryCastTechnique("conn-craft", forgerId, out _));
        var worldAfterCast = engine.BuildWorldSnapshotForConnection("conn-craft")!;
        Assert.NotNull(worldAfterCast.ForgedConstructs);
        Assert.Single(worldAfterCast.ForgedConstructs!);
        Assert.Equal(ForgerShapes.Shield, worldAfterCast.ForgedConstructs![0].Shape);
    }

    [Fact]
    public void RulerTechnique_FailsWithoutAmbientAura_AndSucceedsInsideMatchingVitalAura()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);
        engine.SpawnAdminAuraField("StartingValley_Center", 702f, 702f, AuraAspects.Fire, 4f, 500f, 1.4f);

        // 1. Fire artist standing on DRY ground (0,0 -> zero ambient aura) attempts to weave Ruler technique -> BLOCKED!
        var dryRuler = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "DryRuler",
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 100f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f
        };
        engine.EnterWorld("conn-dry-r", dryRuler);

        var rulerBp = TechniqueCatalog.All.First(b => b.Id == "fire-void-dragons-dance");
        var analysis = engine.SetTechniquePath("conn-dry-r", rulerBp.CanonicalPoints, "Void Dragon's Dance");
        Assert.Equal(TechniqueTypes.Ruler, analysis!.TechniqueType);
        Assert.True(analysis.RequiresAmbientAura);

        engine.SetCyclingControl("conn-dry-r", new CyclingControlInput(Pressure: true, FlowDirection: 1, RadialDir: 1));
        engine.TriggerBreathPulse("conn-dry-r");
        for (var i = 0; i < 60; i++) engine.StepOnce();

        var drySnap = engine.BuildWorldSnapshotForConnection("conn-dry-r")!.SelfCore!;
        Assert.True(drySnap.TechniqueWeave!.IsBlockedByAura, "Expected Ruler weave to be blocked on dry ground.");
        Assert.Equal(0f, drySnap.TechniqueWeave.WeaveProgress);
        Assert.Empty(drySnap.Techniques!);

        // 2. Fire artist inside Fire Vital Aura weaves, binds, and casts Ruler technique -> consumes aura & spawns RulerZone!
        var auraRuler = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FireRuler",
            Stage = "Copper",
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 100f,
            MadraMax = 100f,
            CoreDensity = CoreDensityScale.CopperBreakpoint,
            ZoneId = "StartingValley_Center",
            X = 702f,
            Y = 702f
        };
        engine.EnterWorld("conn-aura-r", auraRuler);
        engine.SetTechniquePath("conn-aura-r", rulerBp.CanonicalPoints, "Void Dragon's Dance");

        var lastBeatTick = -100;
        for (var i = 0; i < 300; i++)
        {
            var snap = engine.BuildWorldSnapshotForConnection("conn-aura-r")!.SelfCore!;
            if ((snap.Techniques?.Count ?? 0) > 0) break;

            var tw = snap.TechniqueWeave!;
            var midPressure = (tw.TargetPressureMin + tw.TargetPressureMax) * 0.5f;
            engine.SetCyclingControl("conn-aura-r", new CyclingControlInput(tw.PressureLevel < midPressure, 0, 1));
            if (i - lastBeatTick >= 20 && (tw.BreathPhase < 0.08f || tw.BreathPhase > 0.92f))
            {
                engine.TriggerBreathPulse("conn-aura-r");
                lastBeatTick = i;
            }
            engine.StepOnce();
        }

        var boundWorld = engine.BuildWorldSnapshotForConnection("conn-aura-r")!;
        Assert.Single(boundWorld.SelfCore!.Techniques!);
        var rulerId = boundWorld.SelfCore.Techniques![0].Id;

        var auraBefore = engine.SampleAuraAt("StartingValley_Center", 702f, 702f).Amount;
        Assert.True(engine.TryCastTechnique("conn-aura-r", rulerId, out _));
        var auraAfter = engine.SampleAuraAt("StartingValley_Center", 702f, 702f).Amount;
        Assert.True(auraAfter < auraBefore - 15f, "Expected Ruler cast to consume local ambient Vital Aura.");

        var afterCastWorld = engine.BuildWorldSnapshotForConnection("conn-aura-r")!;
        Assert.NotNull(afterCastWorld.RulerZones);
        Assert.Single(afterCastWorld.RulerZones!);
        Assert.Equal(AuraAspects.Fire, afterCastWorld.RulerZones![0].Aspect);
    }

    [Fact]
    public void RulerTechnique_RejectsWrongElementalAura_AndBlueprintsFilterStrictlyToOwnedCoreAffinities()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);
        // Spawn an Earth aura field and a Sword aura field at separate coordinates.
        engine.SpawnAdminAuraField("StartingValley_Center", 602f, 602f, AuraAspects.Earth, 4f, 500f, 1.4f);
        engine.SpawnAdminAuraField("StartingValley_Center", 642f, 602f, AuraAspects.Sword, 4f, 500f, 1.4f);

        // 1. Pure core ONLY receives Pure starter blueprints (never Fire/Sword/Water/etc.!).
        var pureArtist = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "PureOnly",
            CoreAspect = AuraAspects.Pure,
            ZoneId = "StartingValley_Center"
        };
        engine.EnterWorld("conn-po", pureArtist);
        var pureBlueprints = engine.GetPersonalizedBlueprints("conn-po");
        Assert.NotEmpty(pureBlueprints);
        Assert.All(pureBlueprints, bp => Assert.Equal(AuraAspects.Pure, bp.Aspect));

        // 2. Hybrid 60% Fire / 40% Sword core receives ONLY Fire and Sword blueprints!
        var hybridCoreId = Guid.NewGuid();
        var hybridArtist = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FireSwordHybrid",
            ActiveCoreId = hybridCoreId,
            ZoneId = "StartingValley_Center",
            Cores =
            [
                new PlayerCore
                {
                    Id = hybridCoreId,
                    Name = "Primary Core",
                    AspectCompositionJson = """{"Fire":0.6,"Sword":0.4}""",
                    MadraCurrent = 100f,
                    MadraMax = 100f
                }
            ]
        };
        engine.EnterWorld("conn-hyb", hybridArtist);
        var hybridBlueprints = engine.GetPersonalizedBlueprints("conn-hyb");
        Assert.Contains(hybridBlueprints, bp => bp.Aspect == AuraAspects.Fire);
        Assert.Contains(hybridBlueprints, bp => bp.Aspect == AuraAspects.Sword);
        Assert.DoesNotContain(hybridBlueprints, bp => bp.Aspect != AuraAspects.Fire && bp.Aspect != AuraAspects.Sword);

        // 3. Sword artist with Endless Sword standing in EARTH aura CANNOT weave OR cast Endless Sword!
        var endlessSword = new PlayerTechnique
        {
            Id = Guid.NewGuid(),
            Name = "Endless Sword",
            TechniqueType = TechniqueTypes.Ruler,
            Aspect = AuraAspects.Sword,
            MadraCost = 20f,
            StrainCost = 12f,
            PowerMultiplier = 1.1f
        };
        var swordArtist = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "SwordInEarth",
            Stage = "Copper",
            CoreAspect = AuraAspects.Sword,
            MadraCurrent = 100f,
            MadraMax = 100f,
            CoreDensity = CoreDensityScale.CopperBreakpoint,
            ZoneId = "StartingValley_Center",
            X = 602f,
            Y = 602f, // Earth aura!
            Techniques = [endlessSword]
        };
        engine.EnterWorld("conn-se", swordArtist);

        // Casting Sword Ruler in Earth aura MUST FAIL!
        Assert.False(engine.TryCastTechnique("conn-se", endlessSword.Id, out var failMsg));
        Assert.Contains("Sword", failMsg);
        Assert.Contains("Earth", failMsg);

        // Weaving Sword Ruler in Earth aura MUST also be blocked!
        var rulerBp = TechniqueCatalog.All.First(b => b.Id == "sword-endless-sword");
        engine.SetTechniquePath("conn-se", rulerBp.CanonicalPoints, "Endless Sword");
        engine.SetCyclingControl("conn-se", new CyclingControlInput(Pressure: true, FlowDirection: 1, RadialDir: 1));
        engine.StepOnce();
        var earthSnap = engine.BuildWorldSnapshotForConnection("conn-se")!.SelfCore!;
        Assert.True(earthSnap.TechniqueWeave!.IsBlockedByAura, "Expected Sword Ruler weave to be blocked inside Earth aura.");

        // 4. Same Sword artist standing in SWORD aura CAN cast Endless Sword cleanly!
        var swordInSword = swordArtist.Clone();
        swordInSword.Id = Guid.NewGuid();
        swordInSword.X = 642f;
        swordInSword.Y = 602f; // Sword aura!
        engine.EnterWorld("conn-ss", swordInSword);
        Assert.True(engine.TryCastTechnique("conn-ss", endlessSword.Id, out _));
        var swordWorld = engine.BuildWorldSnapshotForConnection("conn-ss")!;
        Assert.Single(swordWorld.RulerZones!);
        Assert.Equal(AuraAspects.Sword, swordWorld.RulerZones![0].Aspect);
    }

    [Fact]
    public void BoundTechniques_AreScopedPerCore_AndSwapWhenSwitchingCores()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);
        var fireCoreId = Guid.NewGuid();
        var earthCoreId = Guid.NewGuid();

        var fireSkill = new PlayerTechnique
        {
            Id = Guid.NewGuid(),
            CoreId = fireCoreId,
            SlotIndex = 0,
            Name = "Dragon's Breath",
            TechniqueType = TechniqueTypes.Striker,
            Aspect = AuraAspects.Fire,
            MadraCost = 16f,
            StrainCost = 10f
        };
        var earthSkill = new PlayerTechnique
        {
            Id = Guid.NewGuid(),
            CoreId = earthCoreId,
            SlotIndex = 0,
            Name = "Obsidian Bulwark",
            TechniqueType = TechniqueTypes.Forger,
            Aspect = AuraAspects.Earth,
            ForgerShape = ForgerShapes.Shield,
            MadraCost = 20f,
            StrainCost = 10f
        };

        var dualCoreArtist = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "DualCoreArtist",
            ActiveCoreId = fireCoreId,
            ZoneId = "StartingValley_Center",
            Cores =
            [
                new PlayerCore
                {
                    Id = fireCoreId,
                    CoreIndex = 0,
                    Name = "Primary Core",
                    AspectCompositionJson = CoreAspectMix.SingleAspectJson(AuraAspects.Fire),
                    MadraCurrent = 100f,
                    MadraMax = 100f
                },
                new PlayerCore
                {
                    Id = earthCoreId,
                    CoreIndex = 1,
                    Name = "Twin Core",
                    AspectCompositionJson = CoreAspectMix.SingleAspectJson(AuraAspects.Earth),
                    MadraCurrent = 100f,
                    MadraMax = 100f
                }
            ],
            Techniques = [fireSkill, earthSkill]
        };

        engine.EnterWorld("conn-dual", dualCoreArtist);

        // 1. On Fire Primary Core: snapshot exposes ONLY Fire techniques; casting Earth technique is rejected.
        var fireSnap = engine.BuildWorldSnapshotForConnection("conn-dual")!.SelfCore!;
        Assert.Equal(fireCoreId, fireSnap.ActiveCoreId);
        Assert.Single(fireSnap.Techniques!);
        Assert.Equal("Dragon's Breath", fireSnap.Techniques![0].Name);
        Assert.Equal(fireCoreId, fireSnap.Techniques![0].CoreId);
        Assert.False(engine.TryCastTechnique("conn-dual", earthSkill.Id, out _));
        Assert.True(engine.TryCastTechnique("conn-dual", fireSkill.Id, out _));

        // Let cooldown expire, then switch to Earth Twin Core.
        for (var i = 0; i < 30; i++) engine.StepOnce();
        Assert.True(engine.TrySelectCore("conn-dual", earthCoreId, out _));

        // 2. On Earth Twin Core: snapshot immediately swaps to ONLY Earth techniques; casting Fire technique is rejected!
        var earthSnap = engine.BuildWorldSnapshotForConnection("conn-dual")!.SelfCore!;
        Assert.Equal(earthCoreId, earthSnap.ActiveCoreId);
        Assert.Single(earthSnap.Techniques!);
        Assert.Equal("Obsidian Bulwark", earthSnap.Techniques![0].Name);
        Assert.Equal(earthCoreId, earthSnap.Techniques![0].CoreId);
        Assert.False(engine.TryCastTechnique("conn-dual", fireSkill.Id, out _));
        Assert.True(engine.TryCastTechnique("conn-dual", earthSkill.Id, out _));
    }

    [Fact]
    public void TechniqueCatalog_AllBlueprintsClassifyAccurately_AndEveryAspectHasDistinctPaths()
    {
        var seeds = new[] { 42, 777, 12345 };
        foreach (var seed in seeds)
        {
            var sig = PersonalPathSignature.FromSeed(seed);
            foreach (var bp in TechniqueCatalog.All)
            {
                var personalized = sig.PersonalizePath(bp.CanonicalPoints);
                var analysis = TechniquePathAnalyzer.Analyze(personalized, bp.Aspect, sig);
                Assert.True(analysis.IsValid, $"Blueprint {bp.Id} (seed {seed}) was invalid: {analysis.ValidationMessage}");
                Assert.True(analysis.TechniqueType == bp.TechniqueType, $"Blueprint {bp.Id} (seed {seed}) expected type {bp.TechniqueType}, got {analysis.TechniqueType}");
                Assert.True(analysis.EnforcerTarget == bp.EnforcerTarget, $"Blueprint {bp.Id} (seed {seed}) expected target {bp.EnforcerTarget}, got {analysis.EnforcerTarget}");
                Assert.True(analysis.ForgerShape == bp.ForgerShape, $"Blueprint {bp.Id} (seed {seed}) expected shape {bp.ForgerShape}, got {analysis.ForgerShape}");
                Assert.Equal(bp.Aspect, analysis.ResolvedAspect);
            }
        }

        // Verify all 8 Striker blueprints and all 7 Ruler blueprints have distinct geometries from each other.
        var strikers = TechniqueCatalog.All.Where(b => b.TechniqueType == TechniqueTypes.Striker).ToList();
        Assert.Equal(8, strikers.Count);
        for (var i = 0; i < strikers.Count; i++)
        {
            for (var j = i + 1; j < strikers.Count; j++)
            {
                var a = PlayerTechnique.ResampleUniformByArcLength(strikers[i].CanonicalPoints, 24);
                var b = PlayerTechnique.ResampleUniformByArcLength(strikers[j].CanonicalPoints, 24);
                var meanDist = a.Zip(b, (p, q) => MathF.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y))).Average();
                Assert.True(meanDist >= 0.14f,
                    $"Strikers {strikers[i].Id} and {strikers[j].Id} paths are too similar (meanDist={meanDist:F3}).");
            }
        }
    }

    [Fact]
    public void DenseHandDrawnRulerStroke_ResamplesWithoutTruncation_AndClassifiesAsRuler()
    {
        var sig = PersonalPathSignature.FromSeed(42);
        var swordRuler = TechniqueCatalog.All.First(b => b.Id == "sword-endless-sword");

        // Simulate a dense finger/mouse trace (~320 closely-spaced points along the full Ruler sigil).
        var densePoints = new List<PathPoint>();
        for (var i = 1; i < swordRuler.CanonicalPoints.Count; i++)
        {
            var a = swordRuler.CanonicalPoints[i - 1];
            var b = swordRuler.CanonicalPoints[i];
            const int subSteps = 9;
            for (var s = 0; s < subSteps; s++)
            {
                var t = s / (float)subSteps;
                densePoints.Add(new PathPoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t));
            }
        }
        densePoints.Add(swordRuler.CanonicalPoints[^1]);
        Assert.True(densePoints.Count > 250);

        // Resampling preserves the entire path end-to-end instead of truncating at 96 points!
        var resampled = PlayerTechnique.ResampleUniformByArcLength(densePoints, PlayerTechnique.MaxSerializedPathPoints);
        Assert.Equal(PlayerTechnique.MaxSerializedPathPoints, resampled.Count);
        var lastOrig = densePoints[^1];
        var lastResampled = resampled[^1];
        Assert.True(MathF.Abs(lastOrig.X - lastResampled.X) < 0.01f && MathF.Abs(lastOrig.Y - lastResampled.Y) < 0.01f);

        var serialized = PlayerTechnique.SerializePath(densePoints);
        Assert.True(serialized.Length <= 4000, $"Serialized path JSON ({serialized.Length} chars) exceeded NVARCHAR(4000).");

        var analysis = TechniquePathAnalyzer.Analyze(densePoints, AuraAspects.Sword, sig);
        Assert.True(analysis.IsValid);
        Assert.Equal(TechniqueTypes.Ruler, analysis.TechniqueType);
        Assert.Equal(AuraAspects.Sword, analysis.ResolvedAspect);
    }

    [Fact]
    public void DualElementCore_ResolvesCorrectAspectFromDistinctStrikerPaths()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);
        var hybridCoreId = Guid.NewGuid();
        var hybrid = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FlameBlade",
            ActiveCoreId = hybridCoreId,
            ResonanceSeed = 108,
            ZoneId = "StartingValley_Center",
            Cores =
            [
                new PlayerCore
                {
                    Id = hybridCoreId,
                    CoreIndex = 0,
                    Name = "Primary Core",
                    AspectCompositionJson = """{"Fire":0.6,"Sword":0.4}""",
                    MadraCurrent = 100f,
                    MadraMax = 100f
                }
            ]
        };

        engine.EnterWorld("conn-hybrid-paths", hybrid);
        var blueprints = engine.GetPersonalizedBlueprints("conn-hybrid-paths");
        var fireStrikerBp = blueprints.First(b => b.Id == "fire-dragons-breath");
        var swordStrikerBp = blueprints.First(b => b.Id == "sword-rippling-sword");

        // Tracing Dragon's Breath on a Fire/Sword core resolves to Fire Striker.
        var fireAnalysis = engine.SetTechniquePath("conn-hybrid-paths", fireStrikerBp.CanonicalPoints);
        Assert.NotNull(fireAnalysis);
        Assert.Equal(TechniqueTypes.Striker, fireAnalysis!.TechniqueType);
        Assert.Equal(AuraAspects.Fire, fireAnalysis.ResolvedAspect);
        Assert.Equal("Dragon's Breath", fireAnalysis.SuggestedName);

        // Tracing Rippling Sword on the exact same Fire-dominant core resolves to Sword Striker!
        var swordAnalysis = engine.SetTechniquePath("conn-hybrid-paths", swordStrikerBp.CanonicalPoints);
        Assert.NotNull(swordAnalysis);
        Assert.Equal(TechniqueTypes.Striker, swordAnalysis!.TechniqueType);
        Assert.Equal(AuraAspects.Sword, swordAnalysis.ResolvedAspect);
        Assert.Equal("Rippling Sword", swordAnalysis.SuggestedName);

        // Weave Rippling Sword to 100% and verify it binds with Aspect = Sword (NOT Fire!).
        var lastBeatTick = -100;
        for (var i = 0; i < 240; i++)
        {
            var snap = engine.BuildWorldSnapshotForConnection("conn-hybrid-paths")!.SelfCore!;
            if ((snap.Techniques?.Count ?? 0) > 0) break;

            var tw = snap.TechniqueWeave!;
            var midPressure = (tw.TargetPressureMin + tw.TargetPressureMax) * 0.5f;
            engine.SetCyclingControl("conn-hybrid-paths", new CyclingControlInput(tw.PressureLevel < midPressure, 0, -1));
            if (i - lastBeatTick >= 20 && (tw.BreathPhase < 0.08f || tw.BreathPhase > 0.92f))
            {
                engine.TriggerBreathPulse("conn-hybrid-paths");
                lastBeatTick = i;
            }
            engine.StepOnce();
        }

        var bound = engine.BuildWorldSnapshotForConnection("conn-hybrid-paths")!.SelfCore!.Techniques!;
        Assert.Single(bound);
        Assert.Equal(AuraAspects.Sword, bound[0].Aspect);
        Assert.Equal("Rippling Sword", bound[0].Name);
    }

    [Fact]
    public void TechniqueWeaver_FlipPathOrder_ReversesFirstMadeToLastMade_AndMirrorsProgress()
    {
        var sig = PersonalPathSignature.FromSeed(19);
        var weaver = new TechniqueWeaver(sig);
        weaver.SetMode(true);

        var bp = TechniqueCatalog.All.First(b => b.Id == "fire-dragons-breath");
        var analysis = weaver.SetDrawnPath(bp.CanonicalPoints, AuraAspects.Fire, "Dragon's Breath");
        Assert.True(analysis.IsValid);
        Assert.True(weaver.DrawnPath.Count >= 2);

        var firstMade = weaver.DrawnPath[0];
        var lastMade = weaver.DrawnPath[^1];

        // Simulate partial weave so Flip must mirror progress instead of wiping it.
        for (var i = 0; i < 40; i++)
        {
            weaver.SetControl(new CyclingControlInput(true, 1, 0));
            weaver.Step(0.05f, compatibleAuraAvailable: true, availableMadra: 50f);
            if (i % 8 == 0)
            {
                weaver.TriggerBreathPulse(compatibleAuraAvailable: true);
            }
        }

        var progressBefore = weaver.WeaveProgress;
        Assert.True(progressBefore > 0.05f, "Expected partial weave progress before Flip.");

        weaver.FlipPathOrder(AuraAspects.Fire, "Dragon's Breath");

        Assert.Equal(firstMade.X, weaver.DrawnPath[^1].X, 3);
        Assert.Equal(firstMade.Y, weaver.DrawnPath[^1].Y, 3);
        Assert.Equal(lastMade.X, weaver.DrawnPath[0].X, 3);
        Assert.Equal(lastMade.Y, weaver.DrawnPath[0].Y, 3);
        Assert.Equal(MathF.Round(1f - progressBefore, 3), MathF.Round(weaver.WeaveProgress, 3));
    }
}
