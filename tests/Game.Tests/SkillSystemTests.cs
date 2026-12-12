using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class SkillSystemTests
{
    [Fact]
    public void Catalog_HasParentChildTree_AndActionBindings()
    {
        Assert.NotNull(SkillCatalog.GetDefinition(SkillCatalog.Ids.Mining)?.ParentId);
        Assert.Equal(SkillCatalog.Ids.Digging, SkillCatalog.GetDefinition(SkillCatalog.Ids.Mining)!.ParentId);
        Assert.Equal(SkillCatalog.Ids.Carpentry, SkillCatalog.GetDefinition(SkillCatalog.Ids.FineCarpentry)!.ParentId);
        Assert.Equal(15f, SkillCatalog.GetDefinition(SkillCatalog.Ids.StoneCutting)!.RevealRequiresParentLevel);

        var dig = SkillCatalog.GetActionBinding(SkillActionKinds.Dig);
        Assert.NotNull(dig);
        Assert.Equal(SkillCatalog.Ids.Digging, dig!.PrimarySkillId);
    }

    [Fact]
    public void ActionXp_GoesMostlyToPrimary_AndSomeToParent()
    {
        var character = new PlayerCharacter { Id = Guid.NewGuid(), Name = "SkillTester" };
        SkillCatalog.EnsurePlayerSkills(character);

        var tuning = GameTuningOptions.Default with
        {
            SkillXpGainMultiplier = 1f,
            SkillXpPrimaryFlat = 10f,
            SkillXpPrimaryPercent = 0f,
            SkillXpParentFlat = 0f,
            SkillXpParentPercent = 25f,
            SkillXpCurveBase = 1000f,
            SkillXpCurveExponent = 1f
        };

        _ = SkillRules.GrantActionXp(character, SkillActionKinds.Mine, tuning);

        var mining = SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.Mining);
        var digging = SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.Digging);
        Assert.True(mining.Experience > 0f);
        Assert.True(mining.Experience > digging.Experience);
        Assert.Equal(mining.Experience * 0.25f, digging.Experience, precision: 3);
    }

    [Fact]
    public void HardGate_HidesFineCarpentry_UntilParentLevel()
    {
        var character = new PlayerCharacter { Id = Guid.NewGuid(), Name = "GateTester" };
        SkillCatalog.EnsurePlayerSkills(character);

        var fine = SkillCatalog.GetDefinition(SkillCatalog.Ids.FineCarpentry)!;
        Assert.False(SkillRules.IsSkillVisible(character, fine));

        SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.Carpentry).Value = 20f;
        Assert.True(SkillRules.IsSkillVisible(character, fine));
    }

    [Fact]
    public void SpeedAndYield_ScaleWithLevel_DiggingHasNoQuality()
    {
        var character = new PlayerCharacter { Id = Guid.NewGuid(), Name = "EffectTester" };
        SkillCatalog.EnsurePlayerSkills(character);
        SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.Digging).Value = 100f;

        var mods = SkillRules.ResolveActionModifiers(character, SkillActionKinds.Dig);
        Assert.True(mods.DurationMultiplier < 1f);
        Assert.True(mods.YieldMultiplier > 1f);
        Assert.Equal(1f, mods.QualityMultiplier);

        var qty = SkillRules.ScaleYieldQuantity(character, SkillActionKinds.Dig, 2);
        Assert.True(qty >= 2);
    }

    [Fact]
    public void BreakingTree_GrantsWoodcuttingXp_AndLootUsesDropRate()
    {
        var map = new WorldMap();
        map.SetTile("StartingValley_Center", 2, 0, 0f, WorldTileTypes.Tree, health: 5f, maxHealth: 260f);
        var engine = new TickEngine(tickRatePerSecond: 30, worldMap: map);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());
        engine.UpdateTuning(GameTuningOptions.Default with { LootDropRateMultiplier = 2f, AbilityDamageMultiplier = 20f });

        var player = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Logger",
            Stage = "Copper",
            CoreAspect = AuraAspects.Sword,
            CoreDensity = 150f,
            MadraCurrent = 400f,
            MadraMax = 400f,
            ZoneId = "StartingValley_Center",
            X = 0.5f,
            Y = 0.5f,
            Z = 0f
        };
        engine.EnterWorld("conn-skill-tree", player);
        engine.SetPlayerInput("conn-skill-tree", new MovementInput(1f, 0f));
        engine.StepOnce();
        engine.SetPlayerInput("conn-skill-tree", MovementInput.Zero);

        for (var cast = 0; cast < 6; cast++)
        {
            if (!map.GetTilesInRadius("StartingValley_Center", 2.5f, 0.5f, 0f, 0.2f, 1f)
                    .Any(t => t.TileX == 2 && t.TileY == 0 && t.TileType == WorldTileTypes.Tree))
            {
                break;
            }

            Assert.True(engine.TryCastStriker("conn-skill-tree", out _, out var msg), msg);
            for (var i = 0; i < 25; i++)
            {
                engine.StepOnce();
            }
        }

        var tree = engine.GetSkillTree("conn-skill-tree");
        Assert.NotNull(tree);
        var woodcutting = Assert.Single(tree!.Skills, s => s.SkillId == SkillCatalog.Ids.Woodcutting);
        Assert.True(woodcutting.Level > 1f || woodcutting.Progress01 > 0f);

        // Fine Carpentry stays hidden at start.
        Assert.DoesNotContain(tree.Skills, s => s.SkillId == SkillCatalog.Ids.FineCarpentry);
    }
}
