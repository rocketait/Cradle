using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public class MadraDensityRulesTests
{
    [Fact]
    public void EffectiveMadra_IsDensityTimesMadra_UsingAuraPoolFactor()
    {
        Assert.Equal(0.60f, MadraDensityRules.ResolvePoolFactor(0f), 2);
        Assert.Equal(60f, MadraDensityRules.EffectiveMadra(100f, 0f), 1);
        Assert.Equal(125f, MadraDensityRules.EffectiveMadra(100f, CoreDensityScale.CopperBreakpoint), 1);
        Assert.Equal(255f, MadraDensityRules.EffectiveMadra(100f, CoreDensityScale.JadeBreakpoint), 1);
    }

    [Fact]
    public void DisplayCastCost_FoundationStriker_AllowsOnlyOneOrTwoCastsFromFullBar()
    {
        const float madraMax = 100f;
        var cost = MadraDensityRules.ResolveDisplayMadraCost(
            authoredMadraCost: 16f,
            coreDensity: 0f);

        Assert.InRange(cost, 45f, 70f);
        var fullCasts = (int)MathF.Floor(madraMax / cost);
        Assert.InRange(fullCasts, 1, 2);
    }

    [Fact]
    public void DisplayCastCost_DropsAsDensityClimbs()
    {
        var foundation = MadraDensityRules.ResolveDisplayMadraCost(16f, 0f);
        var copper = MadraDensityRules.ResolveDisplayMadraCost(16f, CoreDensityScale.CopperBreakpoint);
        var jade = MadraDensityRules.ResolveDisplayMadraCost(16f, CoreDensityScale.JadeBreakpoint);

        Assert.True(copper < foundation);
        Assert.True(jade < copper);
        Assert.True(jade * 3f < foundation);
    }

    [Fact]
    public void LargeRuler_IsGatedUntilCopperDensity()
    {
        Assert.False(MadraDensityRules.MeetsTechniqueDensityGate(
            TechniqueTypes.Ruler,
            madraCost: 20f,
            powerMultiplier: 1.1f,
            coreDensity: 0f,
            out var reason));
        Assert.Contains("Copper", reason, StringComparison.OrdinalIgnoreCase);

        Assert.True(MadraDensityRules.MeetsTechniqueDensityGate(
            TechniqueTypes.Ruler,
            madraCost: 20f,
            powerMultiplier: 1.1f,
            coreDensity: CoreDensityScale.CopperBreakpoint,
            out _));

        Assert.True(MadraDensityRules.MeetsTechniqueDensityGate(
            TechniqueTypes.Striker,
            madraCost: 16f,
            powerMultiplier: 1f,
            coreDensity: 0f,
            out _));
    }

    [Fact]
    public void ForgerDuration_ScalesFromAboutOneSecondAtFoundationToAboutOneMinuteAtJade()
    {
        const float bladeBase = 16f;
        var foundation = MadraDensityRules.ScaleDurationSeconds(bladeBase, 0f);
        var copper = MadraDensityRules.ScaleDurationSeconds(bladeBase, CoreDensityScale.CopperBreakpoint);
        var jade = MadraDensityRules.ScaleDurationSeconds(bladeBase, CoreDensityScale.JadeBreakpoint);

        Assert.InRange(foundation, 0.9f, 1.2f);
        Assert.InRange(copper, 15f, 17f);
        Assert.InRange(jade, 55f, 65f);
    }

    [Fact]
    public void RangeScale_ClimbsWithDensity()
    {
        var foundation = MadraDensityRules.ResolveRangeScale(0f);
        var jade = MadraDensityRules.ResolveRangeScale(CoreDensityScale.JadeBreakpoint);
        Assert.True(foundation < 1f);
        Assert.True(jade > foundation * 1.5f);
    }

    [Fact]
    public void TryCastTechnique_Foundation_BlocksLargeRuler_AndLimitsStrikerCasts()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);
        var coreId = Guid.NewGuid();
        var striker = new PlayerTechnique
        {
            Id = Guid.NewGuid(),
            CoreId = coreId,
            SlotIndex = 0,
            Name = "Test Bolt",
            TechniqueType = TechniqueTypes.Striker,
            Aspect = AuraAspects.Fire,
            MadraCost = 16f,
            StrainCost = 10f,
            BindingMastery = 0f
        };
        var ruler = new PlayerTechnique
        {
            Id = Guid.NewGuid(),
            CoreId = coreId,
            SlotIndex = 1,
            Name = "Grand Domain",
            TechniqueType = TechniqueTypes.Ruler,
            Aspect = AuraAspects.Fire,
            MadraCost = 20f,
            StrainCost = 12f,
            PowerMultiplier = 1.1f
        };

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FoundationCaster",
            Stage = "Foundation",
            ActiveCoreId = coreId,
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f,
            Cores =
            [
                new PlayerCore
                {
                    Id = coreId,
                    Name = "Primary",
                    AspectCompositionJson = """{"Fire":1}""",
                    MadraCurrent = 100f,
                    MadraMax = 100f,
                    CoreDensity = 0f
                }
            ],
            Techniques = [striker, ruler]
        };

        engine.EnterWorld("conn-density", character);
        engine.SpawnAdminAuraField("StartingValley_Center", 0f, 0f, AuraAspects.Fire, 4f, 500f, 1.4f);

        Assert.False(engine.TryCastTechnique("conn-density", ruler.Id, out var gateMsg));
        Assert.Contains("Copper", gateMsg, StringComparison.OrdinalIgnoreCase);

        var casts = 0;
        while (engine.TryCastTechnique("conn-density", striker.Id, out _))
        {
            casts++;
            // Clear cooldown between casts.
            for (var i = 0; i < 90; i++)
            {
                engine.StepOnce();
            }

            Assert.True(casts <= 3, "Foundation should not sustain more than a couple of full casts.");
        }

        Assert.InRange(casts, 1, 2);
    }

    [Fact]
    public void TryCastTechnique_Forger_ExpiresQuicklyAtFoundation_PersistsAtJade()
    {
        static (TickEngine Engine, Guid TechId) SpawnForger(string conn, string stage, float density)
        {
            var engine = new TickEngine(tickRatePerSecond: 30);
            var coreId = Guid.NewGuid();
            var forger = new PlayerTechnique
            {
                Id = Guid.NewGuid(),
                CoreId = coreId,
                SlotIndex = 0,
                Name = "Test Blade",
                TechniqueType = TechniqueTypes.Forger,
                Aspect = AuraAspects.Sword,
                ForgerShape = ForgerShapes.Blade,
                MadraCost = 8f,
                StrainCost = 8f,
                BindingMastery = 50f
            };

            var character = new PlayerCharacter
            {
                Id = Guid.NewGuid(),
                AccountId = Guid.NewGuid(),
                Name = $"{stage}Forger",
                Stage = stage,
                ActiveCoreId = coreId,
                ZoneId = "StartingValley_Center",
                X = 0f,
                Y = 0f,
                Cores =
                [
                    new PlayerCore
                    {
                        Id = coreId,
                        Name = "Primary",
                        AspectCompositionJson = """{"Sword":1}""",
                        MadraCurrent = 200f,
                        MadraMax = 200f,
                        CoreDensity = density
                    }
                ],
                Techniques = [forger]
            };

            engine.EnterWorld(conn, character);
            Assert.True(engine.TryCastTechnique(conn, forger.Id, out var msg), msg);
            return (engine, forger.Id);
        }

        var (foundationEngine, _) = SpawnForger("conn-found-forge", "Foundation", 0f);
        Assert.Single(foundationEngine.BuildWorldSnapshotForConnection("conn-found-forge")!.ForgedConstructs!);
        // Foundation Forger blade ~1s; advance ~2s of sim time.
        for (var i = 0; i < 70; i++)
        {
            foundationEngine.StepOnce();
        }

        Assert.True(
            (foundationEngine.BuildWorldSnapshotForConnection("conn-found-forge")!.ForgedConstructs?.Count ?? 0) == 0,
            "Foundation forged blade should expire within ~2 seconds.");

        var (jadeEngine, _) = SpawnForger("conn-jade-forge", "Jade", CoreDensityScale.JadeBreakpoint);
        Assert.Single(jadeEngine.BuildWorldSnapshotForConnection("conn-jade-forge")!.ForgedConstructs!);
        for (var i = 0; i < 70; i++)
        {
            jadeEngine.StepOnce();
        }

        Assert.Single(jadeEngine.BuildWorldSnapshotForConnection("conn-jade-forge")!.ForgedConstructs!);
    }

    [Fact]
    public void StageTable_IsOrderedAndCoversFoundationThroughGold()
    {
        var table = MadraDensityRules.StageTable;
        Assert.Equal(5, table.Count);
        Assert.Equal("Foundation", table[0].Stage);
        Assert.Equal("Gold", table[^1].Stage);
        for (var i = 1; i < table.Count; i++)
        {
            Assert.True(table[i].DensityFloor >= table[i - 1].DensityFloor);
            Assert.True(table[i].ForgerDurationSecondsAtFloor > table[i - 1].ForgerDurationSecondsAtFloor);
        }
    }
}
