using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class TechniqueEffectTests
{
    [Fact]
    public void EnforcerLegs_SpeedDiffersByAspect_FireBurstsWindSustains()
    {
        var fire = TechniqueEffectCatalog.ResolveEnforcer(AuraAspects.Fire, EnforcerTargets.Legs, 1f);
        var wind = TechniqueEffectCatalog.ResolveEnforcer(AuraAspects.Wind, EnforcerTargets.Legs, 1f);
        var water = TechniqueEffectCatalog.ResolveEnforcer(AuraAspects.Water, EnforcerTargets.Legs, 1f);

        Assert.True(fire.MoveSpeedBonus > wind.MoveSpeedBonus);
        Assert.True(fire.DurationSeconds < water.DurationSeconds);
        Assert.True(wind.MoveSpeedBonus > water.MoveSpeedBonus);
    }

    [Fact]
    public void EarthFullBody_GrantsMitigationAndCarryRelief()
    {
        var earth = TechniqueEffectCatalog.ResolveEnforcer(AuraAspects.Earth, EnforcerTargets.FullBody, 1f);
        Assert.True(earth.DamageMitigation >= 0.20f);
        Assert.True(earth.CarryEncumbranceRelief >= 0.25f);
        Assert.Equal(0f, earth.HealPerSecond);
    }

    [Fact]
    public void LifeFullBody_HealsWithOverhealCap()
    {
        var life = TechniqueEffectCatalog.ResolveEnforcer(AuraAspects.Life, EnforcerTargets.FullBody, 1f);
        Assert.True(life.HealPerSecond > 1f);
        Assert.True(life.OverhealCapacity > 10f);
        Assert.True(life.DamageMitigation < 0.25f);
    }

    [Fact]
    public void LifeIsWeakAgainstNonLivingMaterials()
    {
        var (woodMult, _) = CombatRules.EvaluateElementalMultiplier(AuraAspects.Life, DamageTargetMaterial.Wood);
        var (stoneMult, _) = CombatRules.EvaluateElementalMultiplier(AuraAspects.Life, DamageTargetMaterial.Stone);
        var (terrainMult, _) = CombatRules.EvaluateElementalMultiplier(AuraAspects.Life, DamageTargetMaterial.Terrain);

        Assert.True(woodMult <= 0.40f);
        Assert.True(stoneMult <= 0.30f);
        Assert.True(terrainMult <= 0.35f);
    }

    [Fact]
    public void CondensedStone_IsDistinctFromRoughStone_AndNotDefaultRepairMaterial()
    {
        Assert.NotEqual(ResourceDropRules.RoughStoneId, ResourceDropRules.CondensedStoneId);
        Assert.False(ResourceDropRules.IsRepairMaterial(ResourceDropRules.CondensedStoneId));
        Assert.Contains(
            InventoryRules.BuildStarterItemDefinitions(),
            d => d.Id == ResourceDropRules.CondensedStoneId);
    }

    [Fact]
    public void PhantomHandsProfile_CanFollowElevated_WhilePackMuleCannot()
    {
        var mule = HaulerMobility.Resolve(HaulerMobilityProfiles.PackMule);
        var hands = HaulerMobility.Resolve(HaulerMobilityProfiles.PhantomHands);
        var ram = HaulerMobility.Resolve(HaulerMobilityProfiles.ClimbingRam);

        Assert.False(mule.CanFollowOntoElevatedSurfaces);
        Assert.True(hands.CanFollowOntoElevatedSurfaces);
        Assert.True(ram.CanUseStairs);
        Assert.True(ram.CanUseRamps);
    }

    [Fact]
    public void TechniqueCatalog_IncludesForcePhantomHandsOrb()
    {
        var bp = TechniqueCatalog.All.First(b => b.Id == "force-phantom-hands");
        Assert.Equal(AuraAspects.Force, bp.Aspect);
        Assert.Equal(TechniqueTypes.Forger, bp.TechniqueType);
        Assert.Equal(ForgerShapes.Orb, bp.ForgerShape);
        Assert.True(TechniqueEffectCatalog.IsPhantomHandsForger(bp.Aspect, bp.ForgerShape));
    }

    [Fact]
    public void NegativeMitigation_AmplifiesDamageAboveBaseline()
    {
        var (baseDmg, _) = CombatRules.ComputeDamage(10f, 50f, 1f, 1f, AuraAspects.Fire, DamageTargetMaterial.Player, AuraAspects.Water, defenderMitigation: 0f);
        var (amped, _) = CombatRules.ComputeDamage(10f, 50f, 1f, 1f, AuraAspects.Fire, DamageTargetMaterial.Player, AuraAspects.Water, defenderMitigation: -0.30f);
        Assert.True(amped > baseDmg);
    }
}
