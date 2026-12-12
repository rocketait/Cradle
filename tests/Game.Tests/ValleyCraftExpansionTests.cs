using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public class ValleyCraftExpansionTests
{
    [Fact]
    public void Catalog_IncludesRangedTrappingRidingCookingTailoring()
    {
        var ids = InventoryRules.BuildStarterItemDefinitions()
            .Select(d => d.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Contains(ValleyCraftExpansionCatalog.HuntingBowId, ids);
        Assert.Contains(ValleyCraftExpansionCatalog.LightCrossbowId, ids);
        Assert.Contains(ValleyCraftExpansionCatalog.ThrowingKnifeId, ids);
        Assert.Contains(ValleyCraftExpansionCatalog.SnareKitId, ids);
        Assert.Contains(ValleyCraftExpansionCatalog.SimpleBridleId, ids);
        Assert.Contains(ValleyCraftExpansionCatalog.CookingPotId, ids);
        Assert.Contains(ValleyCraftExpansionCatalog.BoneNeedleId, ids);
        Assert.Contains(ValleyCraftExpansionCatalog.LinenCloakId, ids);
        Assert.Contains(ValleyCraftExpansionCatalog.HideVestId, ids);
        Assert.Contains(ResourceDropRules.TrailBreadId, ids);
        Assert.Contains(ValleyCraftExpansionCatalog.FireBloomSeedId, ids);

        var bow = InventoryRules.BuildStarterItemDefinitions()
            .Single(d => d.Id == ValleyCraftExpansionCatalog.HuntingBowId);
        var shoot = Assert.Single(ItemActionCatalog.Parse(bow.ActionsJson), a => a.Id == "shoot");
        Assert.Equal(ItemActionKinds.Attack, shoot.Kind);
        Assert.Equal(PhysicalDamageTypes.Pierce, PhysicalDamageTypes.FromItemActionId(shoot.Id));
    }

    [Fact]
    public void Skills_BowsTrappingRidingTailoring_Bound()
    {
        Assert.Equal(SkillCatalog.Ids.Bows, SkillCatalog.GetActionBinding(SkillActionKinds.WeaponPierce)!.PrimarySkillId);
        Assert.Equal(SkillCatalog.Ids.Trapping, SkillCatalog.GetActionBinding(SkillActionKinds.SetTrap)!.PrimarySkillId);
        Assert.Equal(SkillCatalog.Ids.Riding, SkillCatalog.GetActionBinding(SkillActionKinds.RideMount)!.PrimarySkillId);
        Assert.Equal(SkillCatalog.Ids.Tailoring, SkillCatalog.GetActionBinding(SkillActionKinds.CraftCloth)!.PrimarySkillId);
        Assert.Equal(SkillCatalog.Ids.Fighting, SkillCatalog.GetParentId(SkillCatalog.Ids.Bows));
        Assert.Equal(SkillCatalog.Ids.Hunting, SkillCatalog.GetParentId(SkillCatalog.Ids.Trapping));

        var pierceBinding = SkillStatCatalog.GetWeaponBinding(PhysicalDamageTypes.Pierce);
        Assert.NotNull(pierceBinding);
        Assert.Equal(SkillCatalog.Ids.Bows, pierceBinding!.SkillId);
    }

    [Fact]
    public void Recipes_CookingLoopAndTailoringExist()
    {
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-simple-stew"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-trail-bread"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-roasted-meat"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-herbal-tea"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-trail-rations"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-cooking-pot"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-hunting-bow"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-snare-kit"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-simple-bridle"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-linen-cloak"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-hide-vest"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-padded-jacket"));

        var stew = CraftRecipeCatalog.GetRecipe("combine-simple-stew")!;
        Assert.Contains(stew.Inputs, i => i.ItemDefinitionId == ValleyCraftExpansionCatalog.CookingPotId);
        Assert.Contains(stew.Outputs, o => o.ItemDefinitionId == ValleyCraftExpansionCatalog.CookingPotId);
        Assert.True(stew.AllowsHandCraft);
    }

    [Fact]
    public void AuraFloraVariants_EmitMatchingAspects()
    {
        Assert.Equal(AuraAspects.Fire, SacredFloraCatalog.EmissionFor(WorldTileTypes.FireBloom)!.Value.Aspect);
        Assert.Equal(AuraAspects.Water, SacredFloraCatalog.EmissionFor(WorldTileTypes.WaterLotus)!.Value.Aspect);
        Assert.Equal(AuraAspects.Wind, SacredFloraCatalog.EmissionFor(WorldTileTypes.WindReed)!.Value.Aspect);
        Assert.Equal(AuraAspects.Earth, SacredFloraCatalog.EmissionFor(WorldTileTypes.EarthMoss)!.Value.Aspect);
        Assert.Equal(AuraAspects.Sword, SacredFloraCatalog.EmissionFor(WorldTileTypes.SwordBramble)!.Value.Aspect);

        Assert.True(WorldTileTypes.IsAuraFlora(WorldTileTypes.FireBloom));
        Assert.True(WorldTileTypes.IsLivingFlora(WorldTileTypes.SwordBramble));
        Assert.Equal(WorldTileTypes.FireBloom, FloraCatalog.PlantedTileTypeForSeed(ValleyCraftExpansionCatalog.FireBloomSeedId));

        var flora = SacredFloraCatalog.BuildStarterSacredFlora();
        Assert.Contains(flora, t => t.TileType == WorldTileTypes.FireBloom);
        Assert.Contains(flora, t => t.TileType == WorldTileTypes.SwordBramble);
    }

    [Fact]
    public void AuraLivestock_HaveEmissions_AndDomesticCatalog()
    {
        Assert.Equal(AuraAspects.Fire, ValleyCraftExpansionCatalog.AuraEmissionForHauler(HaulerMobilityProfiles.FireSheep)!.Value.Aspect);
        Assert.Equal(AuraAspects.Life, ValleyCraftExpansionCatalog.AuraEmissionForHauler(HaulerMobilityProfiles.LifeGoat)!.Value.Aspect);
        Assert.NotNull(DomesticAnimalCatalog.GetByProfile(HaulerMobilityProfiles.WaterChicken));
        Assert.NotNull(DomesticAnimalCatalog.GetByProfile(HaulerMobilityProfiles.EarthCow));

        var animals = DomesticAnimalCatalog.BuildStarterDomesticAnimals();
        Assert.Contains(animals, a => a.HaulerProfile == HaulerMobilityProfiles.FireSheep);
        Assert.Contains(animals, a => a.HaulerProfile == HaulerMobilityProfiles.LifeGoat);
    }

    [Fact]
    public void SurvivalNeeds_FoodRestoresHungerAndThirst_DrainSoftensMove()
    {
        var ch = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Hungry",
            Hunger = 10f,
            MaxHunger = 100f,
            Thirst = 10f,
            MaxThirst = 100f
        };

        SurvivalNeedsRules.EnsureDefaults(ch);
        Assert.True(SurvivalNeedsRules.ResolveMoveSpeedMultiplier(ch) < 1f);

        var restore = SurvivalNeedsRules.RestoreForItem(ResourceDropRules.SimpleStewId);
        Assert.NotNull(restore);
        SurvivalNeedsRules.ApplyRestore(ch, restore!.Value.Hunger, restore.Value.Thirst);
        Assert.True(ch.Hunger > 40f);
        Assert.True(ch.Thirst > 10f);

        var tea = SurvivalNeedsRules.RestoreForItem(ResourceDropRules.HerbalTeaId);
        Assert.NotNull(tea);
        Assert.True(tea!.Value.Thirst > tea.Value.Hunger);

        SurvivalNeedsRules.TickDrain(ch, 60f);
        Assert.True(ch.Hunger < 100f);
        Assert.True(ch.Thirst < 100f);
    }

    [Fact]
    public void HungerThirst_AppearOnCoreSnapshot()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Needs",
            ZoneId = "StartingValley_Center",
            Hunger = 77f,
            Thirst = 66f
        };
        SkillCatalog.EnsurePlayerSkills(character);
        engine.LoadPersonalContainers(
            character.Id,
            InventoryRules.BuildDefaultPersonalContainers(character.Id, includeStarterItems: false));
        engine.EnterWorld("conn-needs", character);

        Assert.True(engine.TryGrantItemToCharacter(
            character.Id, ResourceDropRules.TrailBreadId, 1, null, out _, out var grantedBag));
        Assert.NotNull(grantedBag);

        var inv = engine.GetCharacterInventory("conn-needs")!;
        var breadHost = Assert.Single(inv.Containers, c =>
            c.Items.Any(i => i.ItemDefinitionId == ResourceDropRules.TrailBreadId));
        var bread = Assert.Single(breadHost.Items, i => i.ItemDefinitionId == ResourceDropRules.TrailBreadId);

        Assert.True(engine.TryUseItem("conn-needs", breadHost.ContainerId, bread.ItemId, out var use, out _));
        Assert.True(use.Success, use.Message);
        Assert.Contains("Hunger", use.Message, StringComparison.OrdinalIgnoreCase);

        var snap = engine.BuildWorldSnapshotsForAllPlayers().Single().Snapshot;
        Assert.NotNull(snap.SelfCore);
        Assert.True(snap.SelfCore!.Hunger > 77f);
        Assert.Equal(100f, snap.SelfCore.MaxHunger);
    }

    [Fact]
    public void Livestock_LeadRopeInCatalog_AndHitchPostsSeed()
    {
        Assert.Contains(
            InventoryRules.BuildStarterItemDefinitions().Select(d => d.Id),
            id => string.Equals(id, DomesticAnimalCatalog.LeadRopeId, StringComparison.OrdinalIgnoreCase));
        Assert.True(WorldTileTypes.IsValid(WorldTileTypes.HitchPost));
        Assert.NotNull(ResourceDropRules.BuildCostFor(WorldTileTypes.HitchPost));
        Assert.NotEmpty(DomesticAnimalCatalog.BuildStarterHitchPosts());
    }
}
