using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class PlayerStatSkillsTests
{
    private static PlayerCharacter MakeCharacter(
        string stage = "Foundation",
        float density = 0f,
        string aspect = AuraAspects.Pure)
    {
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "StatTester",
            Stage = stage,
            CoreAspect = aspect,
            CoreDensity = density,
            ZoneId = "StartingValley_Center"
        };
        var core = character.EnsureActiveCore();
        core.CoreDensity = density;
        core.AspectCompositionJson = CoreAspectMix.SingleAspectJson(aspect);
        SkillCatalog.EnsurePlayerSkills(character);
        return character;
    }

    [Fact]
    public void Catalog_IncludesCombatAndSacredArtistSkills()
    {
        Assert.Equal(SkillCatalog.Ids.Fighting, SkillCatalog.GetDefinition(SkillCatalog.Ids.Swords)!.ParentId);
        Assert.Equal(SkillCatalog.Ids.Fighting, SkillCatalog.GetDefinition(SkillCatalog.Ids.Spears)!.ParentId);
        Assert.Equal(SkillCatalog.Ids.Fighting, SkillCatalog.GetDefinition(SkillCatalog.Ids.Crushing)!.ParentId);
        Assert.True(SkillCatalog.GetDefinition(SkillCatalog.Ids.ManaManipulation)!.IsSacredArtsMirror);
        Assert.False(SkillCatalog.GetDefinition(SkillCatalog.Ids.ChannelingPower)!.IsSacredArtsMirror);

        Assert.Equal(SkillCatalog.Ids.Swords, SkillCatalog.GetActionBinding(SkillActionKinds.WeaponSlash)!.PrimarySkillId);
        Assert.Equal(SkillCatalog.Ids.ChannelingPower, SkillCatalog.GetActionBinding(SkillActionKinds.ChannelTechnique)!.PrimarySkillId);
        Assert.Equal(SkillCatalog.Ids.MadraRegen, SkillCatalog.GetActionBinding(SkillActionKinds.CycleMadra)!.PrimarySkillId);
    }

    [Fact]
    public void StageDensity_RaisesBaseAttributes()
    {
        var foundation = MakeCharacter("Foundation", 0f);
        var jade = MakeCharacter("Jade", 350f);

        var f = PlayerStatRules.Resolve(foundation);
        var j = PlayerStatRules.Resolve(jade);

        Assert.True(j.Strength > f.Strength + 10f);
        Assert.True(j.Constitution > f.Constitution + 10f);
        Assert.True(j.Dexterity > f.Dexterity + 10f);
        Assert.True(j.Quickness > f.Quickness + 10f);
    }

    [Fact]
    public void Affinities_NudgeAttributes_FromAspectMix()
    {
        var force = MakeCharacter(aspect: AuraAspects.Force);
        var wind = MakeCharacter(aspect: AuraAspects.Wind);

        var forceStats = PlayerStatRules.Resolve(force);
        var windStats = PlayerStatRules.Resolve(wind);

        Assert.True(forceStats.Strength > windStats.Strength);
        Assert.True(windStats.Quickness > forceStats.Quickness);
        Assert.True(forceStats.ResistCrush > windStats.ResistCrush);
    }

    [Fact]
    public void Blacksmithing_RaisesStrength_CarpentryRaisesDexterity()
    {
        var character = MakeCharacter();
        var baseline = PlayerStatRules.Resolve(character);

        SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.Blacksmithing).Value = 100f;
        SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.Carpentry).Value = 100f;
        var trained = PlayerStatRules.Resolve(character);

        Assert.True(trained.Strength >= baseline.Strength + 7f);
        Assert.True(trained.Dexterity >= baseline.Dexterity + 7f);
    }

    [Fact]
    public void MeleePower_ScalesWithWeaponSkillAndStrength()
    {
        var novice = MakeCharacter();
        var expert = MakeCharacter();
        SkillCatalog.GetOrCreate(expert, SkillCatalog.Ids.Swords).Value = 100f;
        SkillCatalog.GetOrCreate(expert, SkillCatalog.Ids.Fighting).Value = 100f;
        SkillCatalog.GetOrCreate(expert, SkillCatalog.Ids.Blacksmithing).Value = 100f;

        var novicePower = PlayerStatRules.ResolveMeleePowerMultiplier(novice, PhysicalDamageTypes.Slash);
        var expertPower = PlayerStatRules.ResolveMeleePowerMultiplier(expert, PhysicalDamageTypes.Slash);

        Assert.True(expertPower > novicePower + 0.35f);
    }

    [Fact]
    public void PhysicalResists_ReduceComputedPlayerDamage()
    {
        var (raw, _) = CombatRules.ComputeDamage(
            40f, 50f, 1f, 1f, AuraAspects.Sword, DamageTargetMaterial.Player,
            AuraAspects.Pure, defenderMitigation: 0f,
            physicalDamageType: PhysicalDamageTypes.Slash,
            physicalResistMitigation: 0f);

        var (resisted, tag) = CombatRules.ComputeDamage(
            40f, 50f, 1f, 1f, AuraAspects.Sword, DamageTargetMaterial.Player,
            AuraAspects.Pure, defenderMitigation: 0f,
            physicalDamageType: PhysicalDamageTypes.Slash,
            physicalResistMitigation: 0.20f);

        Assert.True(resisted < raw);
        Assert.Equal("RESIST", tag);
    }

    [Fact]
    public void Constitution_RaisesMaxHealthAboveStageFloor()
    {
        var character = MakeCharacter("Copper", 150f);
        character.Stage = "Copper";
        var floor = CombatRules.GetStageMaxHealth("Copper");
        var withSkills = MakeCharacter("Copper", 150f);
        SkillCatalog.GetOrCreate(withSkills, SkillCatalog.Ids.Masonry).Value = 100f;
        SkillCatalog.GetOrCreate(withSkills, SkillCatalog.Ids.Mining).Value = 100f;

        var hp = PlayerStatRules.ResolveMaxHealth(withSkills);
        Assert.True(hp > floor);
        Assert.True(PlayerStatRules.ResolveMaxHealth(character) >= floor * 0.99f);
    }

    [Fact]
    public void ChannelingPower_AndMadraRegen_ScaleSoftlyFromSkills()
    {
        var character = MakeCharacter();
        SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.ChannelingPower).Value = 100f;
        SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.MadraRegen).Value = 100f;
        SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.ChannelToughness).Value = 100f;
        SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.ManaManipulation).Value = 100f;

        var stats = PlayerStatRules.Resolve(character);
        Assert.InRange(stats.ChannelingPowerBonus, 0.15f, 0.20f);
        Assert.InRange(stats.MadraRegenBonus, 0.10f, 0.14f);
        Assert.InRange(stats.ChannelToughnessBonus, 0.10f, 0.14f);
        Assert.True(PlayerStatRules.ResolveTechniquePowerMultiplier(stats) > 1.15f);
        Assert.True(PlayerStatRules.ResolveMadraRegenMultiplier(stats) > 1.10f);
        Assert.True(PlayerStatRules.ResolveChannelStrainSkillMultiplier(stats) < 0.90f);
        Assert.True(PlayerStatRules.ResolveMadraCostSkillMultiplier(stats) < 1f);
    }

    [Fact]
    public void WeaponSlash_GrantsSwordsAndFightingXp()
    {
        var character = MakeCharacter();
        var tuning = GameTuningOptions.Default with
        {
            SkillXpPrimaryFlat = 10f,
            SkillXpParentFlat = 0f,
            SkillXpParentPercent = 25f,
            SkillXpCurveBase = 1000f,
            SkillXpCurveExponent = 1f
        };

        _ = SkillRules.GrantActionXp(character, SkillActionKinds.WeaponSlash, tuning);

        var swords = SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.Swords);
        var fighting = SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.Fighting);
        Assert.True(swords.Experience > 0f);
        Assert.Equal(swords.Experience * 0.25f, fighting.Experience, precision: 3);
    }

    [Fact]
    public void Quickness_RaisesMoveMultiplier()
    {
        var slow = MakeCharacter();
        var fast = MakeCharacter(aspect: AuraAspects.Wind);
        SkillCatalog.GetOrCreate(fast, SkillCatalog.Ids.Spears).Value = 100f;

        var slowMult = PlayerStatRules.ResolveMoveSpeedMultiplier(PlayerStatRules.Resolve(slow));
        var fastMult = PlayerStatRules.ResolveMoveSpeedMultiplier(PlayerStatRules.Resolve(fast));
        Assert.True(fastMult > slowMult);
    }

    [Fact]
    public void TechniqueEffectCatalog_StillScalesWithBoostedPower()
    {
        var baseline = TechniqueEffectCatalog.ResolveEnforcer(AuraAspects.Sword, EnforcerTargets.Arms, power: 1f);
        var boosted = TechniqueEffectCatalog.ResolveEnforcer(AuraAspects.Sword, EnforcerTargets.Arms, power: 1.25f);
        Assert.True(boosted.StrikePowerBonus > baseline.StrikePowerBonus);
    }
}
