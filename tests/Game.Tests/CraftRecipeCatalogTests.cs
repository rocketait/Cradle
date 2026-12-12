using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class CraftRecipeCatalogTests
{
    [Fact]
    public void Catalog_ExcludesCondensedStone_AndBindsCraftSkills()
    {
        Assert.Contains(SkillCatalog.AllDefinitions, d => d.Id == SkillCatalog.Ids.Blacksmithing);
        Assert.Equal(SkillCatalog.Ids.Mining, SkillCatalog.GetParentId(SkillCatalog.Ids.Blacksmithing));

        Assert.Equal(SkillCatalog.Ids.Carpentry, SkillCatalog.GetActionBinding(SkillActionKinds.ProcessWood)!.PrimarySkillId);
        Assert.Equal(SkillCatalog.Ids.Blacksmithing, SkillCatalog.GetActionBinding(SkillActionKinds.CraftMetal)!.PrimarySkillId);

        foreach (var recipe in CraftRecipeCatalog.AllRecipes)
        {
            Assert.DoesNotContain(
                recipe.Inputs,
                i => string.Equals(i.ItemDefinitionId, ResourceDropRules.CondensedStoneId, StringComparison.OrdinalIgnoreCase));
            Assert.True(CraftRecipeKinds.IsKnown(recipe.Kind));
        }
    }

    [Fact]
    public void MostRecipes_RequireStations_CordageAllowsHandCraft()
    {
        var planks = CraftRecipeCatalog.GetRecipe("process-cut-wood-planks")!;
        Assert.Equal(CraftStationKinds.Sawmill, planks.RequiredStationKind);
        Assert.False(planks.AllowsHandCraft);
        Assert.True(CraftStationKinds.HardRequiresStation(planks.RequiredStationKind, planks.AllowsHandCraft));

        var cordage = CraftRecipeCatalog.GetRecipe("process-fiber-cordage")!;
        Assert.Equal(CraftStationKinds.Workbench, cordage.RequiredStationKind);
        Assert.True(cordage.AllowsHandCraft);
        Assert.False(CraftStationKinds.HardRequiresStation(cordage.RequiredStationKind, cordage.AllowsHandCraft));

        var hammer = CraftRecipeCatalog.GetRecipe("combine-scrap-hammer")!;
        Assert.Equal(CraftStationKinds.Forge, hammer.RequiredStationKind);
        Assert.False(hammer.AllowsHandCraft);
    }

    [Fact]
    public void SkillVisibility_AndDiscovery()
    {
        var character = new PlayerCharacter { Id = Guid.NewGuid(), Name = "Crafter" };
        SkillCatalog.EnsurePlayerSkills(character);

        var visibleAtOne = CraftRecipeCatalog.GetSkillVisibleRecipes(character);
        Assert.Contains(visibleAtOne, r => r.Id == "process-cut-wood-planks");
        Assert.DoesNotContain(visibleAtOne, r => r.Id == "combine-plank-bucket");
        Assert.DoesNotContain(visibleAtOne, r => r.RequiresDiscovery);

        SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.Carpentry).Value = 5f;
        var afterCarpentry = CraftRecipeCatalog.GetSkillVisibleRecipes(character);
        Assert.Contains(afterCarpentry, r => r.Id == "combine-plank-bucket");
        Assert.DoesNotContain(afterCarpentry, r => r.Id == "combine-fine-haft");

        SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.Carpentry).Value = 15f;
        var discovered = CraftRecipeCatalog.GetSkillVisibleRecipes(
            character,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "combine-fine-haft" });
        Assert.Contains(discovered, r => r.Id == "combine-fine-haft");
    }

    [Fact]
    public void StarterItemDefs_AndStations_Exist()
    {
        var ids = InventoryRules.BuildStarterItemDefinitions().Select(d => d.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Contains(CraftRecipeCatalog.WoodPlankId, ids);
        Assert.Contains(CraftRecipeCatalog.ScrapMetalId, ids);
        Assert.Contains("cordage", ids);
        Assert.Contains(ResourceDropRules.WoodenBucketId, ids);
        Assert.Contains(ResourceDropRules.CondensedStoneId, ids);
        Assert.Contains(CraftStationKitCatalog.WorkbenchKitId, ids);
        Assert.Contains(CraftStationKitCatalog.SawmillKitId, ids);
        Assert.Contains(CraftStationKitCatalog.ForgeKitId, ids);

        var stations = InventoryRules.BuildStarterCraftStations();
        Assert.Contains(stations, s => s.ContainerType == ContainerTypes.Workbench);
        Assert.Contains(stations, s => s.ContainerType == ContainerTypes.Sawmill);
        Assert.Contains(stations, s => s.ContainerType == ContainerTypes.Forge);
        Assert.Equal(CraftStationKinds.Sawmill, CraftStationKinds.FromContainerType(ContainerTypes.Sawmill));

        var chest = InventoryRules.BuildStarterWorldContainers()
            .First(c => c.ContainerType == ContainerTypes.WorldChest);
        Assert.Contains(chest.Items, i => i.ItemDefinitionId == CraftRecipeCatalog.ScrapMetalId && i.Quantity >= 1);
        Assert.Contains(chest.Items, i => i.ItemDefinitionId == ResourceDropRules.CutWoodId && i.Quantity >= 1);
        Assert.Contains(chest.Items, i => i.ItemDefinitionId == ResourceDropRules.PlantFiberId && i.Quantity >= 1);
    }

    [Fact]
    public void TryCraft_HandCordage_SpendsAndDeposits()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());
        engine.LoadWorldContainers(InventoryRules.BuildStarterCraftStations("StartingValley_Center"));

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "CordSpinner",
            ZoneId = "StartingValley_Center",
            // Far from seeded workbench (~4.5,1.5) so this is a true hand craft.
            X = -20f,
            Y = -20f,
            Z = 0f,
            Stage = "Foundation"
        };
        SkillCatalog.EnsurePlayerSkills(character);
        SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.Carpentry).Value = 5f;

        var personal = InventoryRules.BuildDefaultPersonalContainers(character.Id, includeStarterItems: false);
        var pockets = personal.First(c => c.ContainerType == ContainerTypes.Pockets);
        pockets.Items.Add(new InventoryItem
        {
            Id = Guid.NewGuid(),
            ContainerId = pockets.Id,
            ItemDefinitionId = ResourceDropRules.PlantFiberId,
            Quantity = 6,
            SlotIndex = 0,
            UpdatedAt = DateTime.UtcNow
        });

        const string connectionId = "craft-test-conn";
        engine.LoadPersonalContainers(character.Id, personal);
        engine.EnterWorld(connectionId, character);

        Assert.True(engine.TryCraftRecipe(connectionId, "process-fiber-cordage", out var result));
        Assert.True(result.Success);

        for (var i = 0; i < 60; i++)
        {
            engine.StepOnce();
        }

        var fiberLeft = engine.CountItemsInReach(connectionId, ResourceDropRules.PlantFiberId);
        var cordage = engine.CountItemsInReach(connectionId, "cordage");
        Assert.Equal(3, fiberLeft);
        Assert.Equal(1, cordage);
    }

    [Fact]
    public void TryCraft_SawPlanks_FailsWithoutSawmill()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());
        // No world stations loaded.

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Sawyer",
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f,
            Z = 0f,
            Stage = "Foundation"
        };
        SkillCatalog.EnsurePlayerSkills(character);

        var personal = InventoryRules.BuildDefaultPersonalContainers(character.Id, includeStarterItems: false);
        var pockets = personal.First(c => c.ContainerType == ContainerTypes.Pockets);
        pockets.Items.Add(new InventoryItem
        {
            Id = Guid.NewGuid(),
            ContainerId = pockets.Id,
            ItemDefinitionId = ResourceDropRules.CutWoodId,
            Quantity = 4,
            SlotIndex = 0,
            UpdatedAt = DateTime.UtcNow
        });

        const string connectionId = "saw-test-conn";
        engine.LoadPersonalContainers(character.Id, personal);
        engine.EnterWorld(connectionId, character);

        Assert.False(engine.TryCraftRecipe(connectionId, "process-cut-wood-planks", out var result));
        Assert.False(result.Success);
        Assert.Contains("sawmill", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TryCraft_StartsTimedCast_DoesNotSpendImmediately()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "TimedCrafter",
            ZoneId = "StartingValley_Center",
            X = -20f,
            Y = -20f,
            Z = 0f,
            Stage = "Foundation"
        };
        SkillCatalog.EnsurePlayerSkills(character);
        SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.Carpentry).Value = 5f;

        var personal = InventoryRules.BuildDefaultPersonalContainers(character.Id, includeStarterItems: false);
        var pockets = personal.First(c => c.ContainerType == ContainerTypes.Pockets);
        pockets.Items.Add(new InventoryItem
        {
            Id = Guid.NewGuid(),
            ContainerId = pockets.Id,
            ItemDefinitionId = ResourceDropRules.PlantFiberId,
            Quantity = 6,
            SlotIndex = 0,
            UpdatedAt = DateTime.UtcNow
        });

        const string connectionId = "craft-cast-conn";
        engine.LoadPersonalContainers(character.Id, personal);
        engine.EnterWorld(connectionId, character);

        Assert.True(engine.TryCraftRecipe(connectionId, "process-fiber-cordage", out var result));
        Assert.True(result.Success);
        Assert.Contains("…", result.Message);
        Assert.Equal(6, engine.CountItemsInReach(connectionId, ResourceDropRules.PlantFiberId));
        Assert.Equal(0, engine.CountItemsInReach(connectionId, "cordage"));

        // One tick is not enough for the 0.75s+ floor.
        engine.StepOnce();
        Assert.Equal(6, engine.CountItemsInReach(connectionId, ResourceDropRules.PlantFiberId));

        for (var i = 0; i < 80; i++)
        {
            engine.StepOnce();
        }

        Assert.Equal(3, engine.CountItemsInReach(connectionId, ResourceDropRules.PlantFiberId));
        Assert.Equal(1, engine.CountItemsInReach(connectionId, "cordage"));
    }

    [Fact]
    public void StationStorage_DiscoversHiddenRecipe()
    {
        var character = new PlayerCharacter { Id = Guid.NewGuid(), Name = "Discoverer" };
        SkillCatalog.EnsurePlayerSkills(character);
        SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.Carpentry).Value = 5f;

        Assert.DoesNotContain(
            CraftRecipeCatalog.GetSkillVisibleRecipes(character, CraftRecipeCatalog.GetDiscoveredRecipeIds(character)),
            r => r.Id == "combine-fine-haft");

        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            [CraftRecipeCatalog.WoodPlankId] = 1,
            ["cordage"] = 2
        };
        var matches = CraftRecipeCatalog.MatchRecipesInStationStorage(
            character,
            CraftStationKinds.Workbench,
            counts);
        Assert.Contains(matches, r => r.Id == "combine-fine-haft");

        Assert.True(CraftRecipeCatalog.TryMarkDiscovered(character, "combine-fine-haft"));
        Assert.False(CraftRecipeCatalog.TryMarkDiscovered(character, "combine-fine-haft"));
        Assert.Contains(
            CraftRecipeCatalog.GetDiscoveredRecipeIds(character),
            id => string.Equals(id, "combine-fine-haft", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            CraftRecipeCatalog.GetSkillVisibleRecipes(character, CraftRecipeCatalog.GetDiscoveredRecipeIds(character)),
            r => r.Id == "combine-fine-haft");
    }

    [Fact]
    public void ListingRecipes_AdminReveal_IncludesUndiscovered_NonAdminDoesNot()
    {
        var character = new PlayerCharacter { Id = Guid.NewGuid(), Name = "AdminLister" };
        SkillCatalog.EnsurePlayerSkills(character);
        // Soft gate for Fine Weapon Haft is 5 — still meet skill so discovery is the only blocker for non-admin.
        SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.Carpentry).Value = 5f;

        var discovered = CraftRecipeCatalog.GetDiscoveredRecipeIds(character);
        var playerList = CraftRecipeCatalog.GetListingRecipes(character, discovered, revealAllForAdmin: false);
        Assert.DoesNotContain(playerList, r => r.Id == "combine-fine-haft");
        Assert.DoesNotContain(playerList, r => r.RequiresDiscovery && !discovered.Contains(r.Id));

        var adminList = CraftRecipeCatalog.GetListingRecipes(character, discovered, revealAllForAdmin: true);
        Assert.Equal(CraftRecipeCatalog.AllRecipes.Count, adminList.Count);
        Assert.Contains(adminList, r => r.Id == "combine-fine-haft");
        Assert.Contains(adminList, r => r.Id == "combine-plank-bucket");
    }

    [Fact]
    public void GetCraftBook_AdminSeesLockedAndMissingResourceCards_NonAdminDoesNot()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "CraftViewer",
            ZoneId = "StartingValley_Center",
            X = -20f,
            Y = -20f,
            Z = 0f,
            Stage = "Foundation"
        };
        SkillCatalog.EnsurePlayerSkills(character);
        SkillCatalog.GetOrCreate(character, SkillCatalog.Ids.Carpentry).Value = 5f;

        // Empty pockets — non-admin should see nothing; admin still sees full catalog as locked/missing.
        var personal = InventoryRules.BuildDefaultPersonalContainers(character.Id, includeStarterItems: false);
        engine.LoadPersonalContainers(character.Id, personal);

        const string playerConn = "craft-book-player";
        engine.EnterWorld(playerConn, character, isAdmin: false);
        var playerBook = engine.GetCraftBook(playerConn);
        Assert.NotNull(playerBook);
        Assert.False(playerBook!.IsAdminView);
        Assert.Empty(playerBook.Recipes);

        const string adminConn = "craft-book-admin";
        engine.EnterWorld(adminConn, character, isAdmin: true);
        var adminBook = engine.GetCraftBook(adminConn);
        Assert.NotNull(adminBook);
        Assert.True(adminBook!.IsAdminView);
        Assert.Equal(CraftRecipeCatalog.AllRecipes.Count, adminBook.Recipes.Count);

        var fineHaft = Assert.Single(adminBook.Recipes, r => r.RecipeId == "combine-fine-haft");
        Assert.True(fineHaft.RequiresDiscovery);
        Assert.False(fineHaft.IsDiscovered);
        Assert.False(fineHaft.HasMaterials);
        Assert.False(fineHaft.CanAttempt);
        Assert.Contains("Undiscovered", fineHaft.BlockedReason, StringComparison.OrdinalIgnoreCase);

        var cordage = Assert.Single(adminBook.Recipes, r => r.RecipeId == "process-fiber-cordage");
        Assert.True(cordage.IsDiscovered);
        Assert.False(cordage.HasMaterials);
        Assert.False(cordage.CanAttempt);
        Assert.Contains("Missing", cordage.BlockedReason, StringComparison.OrdinalIgnoreCase);

        // Visibility-only: admins still cannot start an undiscovered craft.
        Assert.False(engine.TryCraftRecipe(adminConn, "combine-fine-haft", out var craftResult));
        Assert.False(craftResult.Success);
        Assert.Contains("unlock", craftResult.Message, StringComparison.OrdinalIgnoreCase);
    }
}
