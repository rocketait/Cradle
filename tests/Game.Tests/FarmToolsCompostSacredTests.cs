using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public class FarmToolsCompostSacredTests
{
    [Fact]
    public void Catalog_IncludesFarmToolsCompostAndSacredSeeds()
    {
        var ids = InventoryRules.BuildStarterItemDefinitions()
            .Select(d => d.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Contains(ResourceDropRules.IronAxeId, ids);
        Assert.Contains(ResourceDropRules.ButcheringKnifeId, ids);
        Assert.Contains(ResourceDropRules.IronSickleId, ids);
        Assert.Contains(ResourceDropRules.IronScytheId, ids);
        Assert.Contains(ResourceDropRules.IronHoeId, ids);
        Assert.Contains(ResourceDropRules.CompostId, ids);
        Assert.Contains(ResourceDropRules.RichCompostId, ids);
        Assert.Contains(ResourceDropRules.AnimalCarcassId, ids);
        Assert.Contains(FloraCatalog.GrainSeedId, ids);
        Assert.Contains(FloraCatalog.AuraTreeSeedId, ids);
        Assert.Contains(FloraCatalog.SacredAuraTreeSeedId, ids);

        var axe = InventoryRules.BuildStarterItemDefinitions()
            .Single(d => d.Id == ResourceDropRules.IronAxeId);
        Assert.Contains(ItemActionCatalog.Parse(axe.ActionsJson), a => a.Kind == ItemActionKinds.Chop);
    }

    [Fact]
    public void Skills_HuntingCookingAlchemy_BoundToGatherCraftTags()
    {
        Assert.Equal(SkillCatalog.Ids.Hunting, SkillCatalog.GetActionBinding(SkillActionKinds.Butcher)!.PrimarySkillId);
        Assert.Equal(SkillCatalog.Ids.Farming, SkillCatalog.GetActionBinding(SkillActionKinds.Till)!.PrimarySkillId);
        Assert.Equal(SkillCatalog.Ids.Farming, SkillCatalog.GetActionBinding(SkillActionKinds.HarvestCrop)!.PrimarySkillId);
        Assert.Equal(SkillCatalog.Ids.Woodcutting, SkillCatalog.GetActionBinding(SkillActionKinds.ChopTree)!.PrimarySkillId);
        Assert.Equal(SkillCatalog.Ids.Cooking, SkillCatalog.GetActionBinding(SkillActionKinds.CraftFood)!.PrimarySkillId);
        Assert.Equal(SkillCatalog.Ids.Alchemy, SkillCatalog.GetActionBinding(SkillActionKinds.CraftPotion)!.PrimarySkillId);
        Assert.Equal(SkillCatalog.Ids.Farming, SkillCatalog.GetParentId(SkillCatalog.Ids.Cooking));
    }

    [Fact]
    public void PreferredTool_BoostsTreeAndGrainYield()
    {
        var swordDrops = ResourceDropRules.GetDrops(WorldTileTypes.Tree, 3, 5, AuraAspects.Sword, "forged-iron-sword");
        var axeDrops = ResourceDropRules.GetDrops(WorldTileTypes.Tree, 3, 5, AuraAspects.Sword, ResourceDropRules.IronAxeId);
        var swordWood = swordDrops.Where(d => d.ItemId == ResourceDropRules.CutWoodId).Sum(d => d.Quantity);
        var axeWood = axeDrops.Where(d => d.ItemId == ResourceDropRules.CutWoodId).Sum(d => d.Quantity);
        Assert.True(axeWood > swordWood);

        var handGrain = ResourceDropRules.GetDrops(WorldTileTypes.GrainCrop, 1, 2, null, null);
        var scytheGrain = ResourceDropRules.GetDrops(
            WorldTileTypes.GrainCrop, 1, 2, null, ResourceDropRules.IronScytheId);
        Assert.True(
            scytheGrain.Sum(d => d.Quantity) > handGrain.Sum(d => d.Quantity));
    }

    [Fact]
    public void Recipes_FarmToolsAndCompostKitchenExist()
    {
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-scrap-axe"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-scrap-hoe"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-scrap-sickle"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-scrap-scythe"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-scrap-butcher-knife"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-basic-compost"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-simple-stew"));
        Assert.NotNull(CraftRecipeCatalog.GetRecipe("combine-herb-tonic"));
        Assert.True(CraftRecipeCatalog.GetRecipe("combine-rich-compost")!.RequiresDiscovery);
    }

    [Fact]
    public void SacredBeast_AscendsAfterLongMadraSoak()
    {
        var progress = new SacredBeastRules.CreatureProgress
        {
            SpeciesId = SacredBeastRules.SpeciesIds.ValleyDeer
        };

        Assert.False(SacredBeastRules.MeetsSacredAscentThreshold(progress));

        // Simulate a long soak in dense Life aura (accelerated ticks for the test).
        for (var i = 0; i < 2000; i++)
        {
            SacredBeastRules.TickMadraExposure(
                progress,
                ambientDensity: 1.2f,
                ambientAmount: 800f,
                dtSeconds: 60f,
                ambientAspect: AuraAspects.Life);
        }

        Assert.True(SacredBeastRules.MeetsSacredAscentThreshold(progress));
        Assert.True(SacredBeastRules.TryAscendToSacredBeast(progress));
        Assert.True(progress.IsSacredBeast);

        var sacredLoot = SacredBeastRules.ButcherLootFor(progress);
        Assert.Contains(sacredLoot, d => d.ItemId == ResourceDropRules.RawMeatId && d.Quantity >= 3);
        Assert.Contains(sacredLoot, d => d.ItemId == "lowgrade-scale");
    }

    [Fact]
    public void AuraTrees_AreLivingFlora_AndEmitLife()
    {
        Assert.True(WorldTileTypes.IsLivingFlora(WorldTileTypes.AuraTree));
        Assert.True(WorldTileTypes.IsAuraFlora(WorldTileTypes.SacredAuraTree));
        Assert.False(WorldTileTypes.IsAuraFlora(WorldTileTypes.Tree));

        var emission = SacredFloraCatalog.EmissionFor(WorldTileTypes.SacredAuraTree);
        Assert.NotNull(emission);
        Assert.Equal(AuraAspects.Life, emission!.Value.Aspect);
        Assert.True(emission.Value.PeakDensity > SacredFloraCatalog.EmissionFor(WorldTileTypes.AuraTree)!.Value.PeakDensity);

        var flora = SacredFloraCatalog.BuildStarterSacredFlora();
        Assert.Contains(flora, t => t.TileType == WorldTileTypes.GrainCrop);
        Assert.Contains(flora, t => t.TileType == WorldTileTypes.AuraTree);
        Assert.Contains(flora, t => t.TileType == WorldTileTypes.SacredAuraTree);
    }

    [Fact]
    public void Butcher_ConvertsCarcass_ToMeatAndHide()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Butcher",
            ZoneId = "StartingValley_Center",
            X = 0.5f,
            Y = 0.5f,
            Z = 0f,
            Stage = "Foundation"
        };
        SkillCatalog.EnsurePlayerSkills(character);

        engine.LoadPersonalContainers(
            character.Id,
            InventoryRules.BuildDefaultPersonalContainers(character.Id, includeStarterItems: false));
        engine.EnterWorld("conn-butcher", character);

        Assert.True(engine.TryGrantItemToCharacter(
            character.Id, ResourceDropRules.AnimalCarcassId, 1, null, out _, out _));
        Assert.True(engine.TryGrantItemToCharacter(
            character.Id, ResourceDropRules.ButcheringKnifeId, 1, null, out _, out _));

        var inv = engine.GetCharacterInventory("conn-butcher")!;
        var backpack = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Backpack);
        var knifeItem = Assert.Single(backpack.Items, i => i.ItemDefinitionId == ResourceDropRules.ButcheringKnifeId);

        Assert.True(engine.TryEquipItem(
            "conn-butcher",
            backpack.ContainerId,
            knifeItem.ItemId,
            out var equipResult,
            out _));
        Assert.True(equipResult.Success, equipResult.Message);

        var equipment = Assert.Single(equipResult.Inventory!.Containers, c => c.ContainerType == ContainerTypes.Equipment);
        var knife = Assert.Single(equipment.Items, i => i.ItemDefinitionId == ResourceDropRules.ButcheringKnifeId);

        Assert.True(engine.TryUseItemAction(
            "conn-butcher",
            equipment.ContainerId,
            knife.ItemId,
            "butcher",
            out var start,
            out _,
            out _));
        Assert.True(start.Success, start.Message);

        for (var i = 0; i < 80; i++)
        {
            engine.StepOnce();
        }

        var tree = engine.GetSkillTree("conn-butcher");
        Assert.NotNull(tree);
        var hunting = Assert.Single(tree!.Skills, s => s.SkillId == SkillCatalog.Ids.Hunting);
        Assert.True(hunting.Level > 1f || hunting.Progress01 > 0f);

        Assert.Equal(0, engine.CountItemsInReach("conn-butcher", ResourceDropRules.AnimalCarcassId));
        Assert.True(engine.CountItemsInReach("conn-butcher", ResourceDropRules.RawMeatId) >= 1);
        Assert.True(engine.CountItemsInReach("conn-butcher", ResourceDropRules.AnimalHideId) >= 1);
    }

    [Fact]
    public void Chop_DamagesTrees_AndAuraFloraSyncsOnLoad()
    {
        var map = new WorldMap();
        map.SetTile("StartingValley_Center", 2, 0, 0f, WorldTileTypes.Tree, health: 40f, maxHealth: 260f);
        var aura = map.SetTile("StartingValley_Center", 4, 0, 0f, WorldTileTypes.AuraTree, health: 320f, maxHealth: 320f);
        Assert.NotNull(aura);

        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());
        engine.SyncAuraFloraSources();

        var sources = engine.GetAuraSources("StartingValley_Center");
        Assert.Contains(sources, s =>
            s.Id == aura!.Id &&
            string.Equals(s.SourceKind, SacredFloraCatalog.AuraSourceKind, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(s.Aspect, AuraAspects.Life, StringComparison.OrdinalIgnoreCase));

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Logger",
            ZoneId = "StartingValley_Center",
            X = 0.5f,
            Y = 0.5f,
            Z = 0f,
            Stage = "Copper",
            CoreAspect = AuraAspects.Sword,
            CoreDensity = 150f,
            MadraCurrent = 400f,
            MadraMax = 400f
        };
        SkillCatalog.EnsurePlayerSkills(character);

        engine.LoadPersonalContainers(
            character.Id,
            InventoryRules.BuildDefaultPersonalContainers(character.Id, includeStarterItems: false));
        engine.EnterWorld("conn-chop", character);
        Assert.True(engine.TryGrantItemToCharacter(
            character.Id, ResourceDropRules.IronAxeId, 1, null, out _, out _));

        var inv = engine.GetCharacterInventory("conn-chop")!;
        var backpack = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Backpack);
        var axeItem = Assert.Single(backpack.Items, i => i.ItemDefinitionId == ResourceDropRules.IronAxeId);

        Assert.True(engine.TryEquipItem(
            "conn-chop",
            backpack.ContainerId,
            axeItem.ItemId,
            out var equip,
            out _));
        Assert.True(equip.Success, equip.Message);

        engine.SetPlayerInput("conn-chop", new MovementInput(1f, 0f));
        engine.StepOnce();
        engine.SetPlayerInput("conn-chop", MovementInput.Zero);

        var equipment = Assert.Single(equip.Inventory!.Containers, c => c.ContainerType == ContainerTypes.Equipment);
        var axe = Assert.Single(equipment.Items, i => i.ItemDefinitionId == ResourceDropRules.IronAxeId);

        var healthBefore = map.GetTile("StartingValley_Center", 2, 0, 0f)!.Health;
        Assert.True(engine.TryUseItemAction(
            "conn-chop",
            equipment.ContainerId,
            axe.ItemId,
            "chop",
            out var chop,
            out _,
            out _));
        Assert.True(chop.Success, chop.Message);
        var healthAfter = map.GetTile("StartingValley_Center", 2, 0, 0f)?.Health ?? 0f;
        Assert.True(healthAfter < healthBefore);
    }
}
