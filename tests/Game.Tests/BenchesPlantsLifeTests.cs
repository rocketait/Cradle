using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class BenchesPlantsLifeTests
{
    [Fact]
    public void BootstrapRecipes_HandWorkbench_ThenStationKits()
    {
        var workbench = CraftRecipeCatalog.GetRecipe("combine-rough-workbench")!;
        Assert.True(workbench.AllowsHandCraft);
        Assert.False(CraftStationKinds.HardRequiresStation(workbench.RequiredStationKind, workbench.AllowsHandCraft));
        Assert.Contains(workbench.Outputs, o => o.ItemDefinitionId == CraftStationKitCatalog.WorkbenchKitId);

        var sawmill = CraftRecipeCatalog.GetRecipe("combine-sawmill-kit")!;
        Assert.Equal(CraftStationKinds.Workbench, sawmill.RequiredStationKind);
        Assert.False(sawmill.AllowsHandCraft);

        var forge = CraftRecipeCatalog.GetRecipe("combine-forge-kit")!;
        Assert.Equal(CraftStationKinds.Workbench, forge.RequiredStationKind);

        var cordage = CraftRecipeCatalog.GetRecipe("process-fiber-cordage")!;
        Assert.True(cordage.SoftGateSkillLevel <= 1.001f);
    }

    [Fact]
    public void PlaceWorkbenchKit_DeploysCraftStationContainer()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "BenchPlacer",
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f,
            Z = 0f,
            Stage = "Foundation"
        };
        var personal = InventoryRules.BuildDefaultPersonalContainers(character.Id, includeStarterItems: false);
        var backpack = personal.First(c => c.ContainerType == ContainerTypes.Backpack);
        var kitItemId = Guid.NewGuid();
        backpack.Items.Add(new InventoryItem
        {
            Id = kitItemId,
            ContainerId = backpack.Id,
            ItemDefinitionId = CraftStationKitCatalog.WorkbenchKitId,
            Quantity = 1,
            SlotIndex = 0,
            UpdatedAt = DateTime.UtcNow
        });
        engine.LoadPersonalContainers(character.Id, personal);

        const string conn = "bench-place";
        engine.EnterWorld(conn, character);
        engine.SetPlayerInput(conn, new MovementInput(1f, 0f));
        engine.StepOnce();
        engine.SetPlayerInput(conn, MovementInput.Zero);

        var ok = engine.TryDropItem(
            conn,
            backpack.Id,
            kitItemId,
            1,
            out var result,
            out _,
            out var placed);
        Assert.True(ok, result.Message);
        Assert.NotNull(placed);
        Assert.Equal(ContainerTypes.Workbench, placed!.ContainerType);
        Assert.Empty(placed.Items);

        var snap = engine.BuildWorldSnapshotForConnection(conn)!;
        Assert.Contains(snap.WorldContainers!, c => c.ContainerType == ContainerTypes.Workbench);
    }

    [Fact]
    public void PlantHerbSeed_PlacesLivingFlora()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Planter",
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f,
            Z = 0f,
            Stage = "Copper",
            Health = 100f,
            MaxHealth = 100f
        };
        SkillCatalog.EnsurePlayerSkills(character);

        var personal = InventoryRules.BuildDefaultPersonalContainers(character.Id, includeStarterItems: false);
        var pockets = personal.First(c => c.ContainerType == ContainerTypes.Pockets);
        var seedId = Guid.NewGuid();
        pockets.Items.Add(new InventoryItem
        {
            Id = seedId,
            ContainerId = pockets.Id,
            ItemDefinitionId = FloraCatalog.HerbSeedId,
            Quantity = 2,
            SlotIndex = 0,
            UpdatedAt = DateTime.UtcNow
        });
        engine.LoadPersonalContainers(character.Id, personal);

        const string conn = "plant-herb";
        engine.EnterWorld(conn, character);
        engine.SetPlayerInput(conn, new MovementInput(1f, 0f));
        engine.StepOnce();
        engine.SetPlayerInput(conn, MovementInput.Zero);

        Assert.True(engine.TryUseItem(conn, pockets.Id, seedId, out var start, out _));
        Assert.Contains("Planting", start.Message, StringComparison.OrdinalIgnoreCase);

        for (var i = 0; i < 80; i++)
        {
            engine.StepOnce();
        }

        var (upserted, _, _) = engine.DrainDirtyWorldGeometry();
        Assert.Contains(upserted, t => t.TileType == WorldTileTypes.Herb);

        var growth = TechniqueEffectCatalog.ResolveLifeGrowth(1f);
        Assert.True(growth.FloraHealAmount > 10f);
        Assert.True(WorldTileTypes.IsLivingFlora(WorldTileTypes.Herb));
    }

    [Fact]
    public void SaplingPromotesToTree_WhenFullyGrown()
    {
        var map = new WorldMap();
        map.SetTile("StartingValley_Center", 3, 3, 0f, WorldTileTypes.Sapling, health: 90f, maxHealth: 90f);
        Assert.True(map.TryPromoteFlora("StartingValley_Center", 3, 3, 0f, out var tree));
        Assert.NotNull(tree);
        Assert.Equal(WorldTileTypes.Tree, tree!.TileType);
        Assert.True(tree.MaxHealth > 90f);
    }

    [Fact]
    public void Thornvine_PulsesForceDamageToNearbyPlayers()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());
        engine.LoadWorldTiles(
        [
            new WorldTile
            {
                Id = Guid.NewGuid(),
                ZoneId = "StartingValley_Center",
                TileX = 0,
                TileY = 0,
                Z = 0f,
                TileType = WorldTileTypes.Thornvine,
                Health = 120f,
                MaxHealth = 120f,
                UpdatedAt = DateTime.UtcNow
            }
        ]);

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Victim",
            ZoneId = "StartingValley_Center",
            X = 0.5f,
            Y = 0.5f,
            Z = 0f,
            Stage = "Foundation",
            Health = 100f,
            MaxHealth = 100f
        };
        engine.LoadPersonalContainers(
            character.Id,
            InventoryRules.BuildDefaultPersonalContainers(character.Id, includeStarterItems: false));
        engine.EnterWorld("thorn-victim", character);

        for (var i = 0; i < 40; i++)
        {
            engine.StepOnce();
        }

        var snap = engine.BuildWorldSnapshotForConnection("thorn-victim")!;
        var self = Assert.Single(snap.Entities, p => p.CharacterId == character.Id);
        Assert.True(self.Health < 100f);
    }

    [Fact]
    public void ExtraFloraAndSeeds_ExistInCatalogs()
    {
        var ids = InventoryRules.BuildStarterItemDefinitions().Select(d => d.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var seed in FloraCatalog.AllSeedIds)
        {
            Assert.Contains(seed, ids);
        }

        Assert.Contains(CraftStationKitCatalog.WorkbenchKitId, ids);
        Assert.Contains(SkillCatalog.AllDefinitions, d => d.Id == SkillCatalog.Ids.Farming);
        Assert.Equal(SkillCatalog.Ids.Farming, SkillCatalog.GetActionBinding(SkillActionKinds.PlantSeed)!.PrimarySkillId);

        var flora = FloraCatalog.BuildStarterExtraFlora();
        Assert.Contains(flora, t => t.TileType == WorldTileTypes.Thornvine);
        Assert.Contains(flora, t => t.TileType == WorldTileTypes.Herb);
        Assert.True(WorldTileTypes.IsLivingFlora(WorldTileTypes.Flower));
        Assert.False(WorldTileTypes.IsLivingFlora(WorldTileTypes.Rock));
    }

    [Fact]
    public void HandCraft_RoughWorkbench_FromFiberCordageLoop()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Bootstrap",
            ZoneId = "StartingValley_Center",
            X = -20f,
            Y = -20f,
            Z = 0f,
            Stage = "Foundation"
        };
        SkillCatalog.EnsurePlayerSkills(character);

        var personal = InventoryRules.BuildDefaultPersonalContainers(character.Id, includeStarterItems: false);
        var pockets = personal.First(c => c.ContainerType == ContainerTypes.Pockets);
        var backpack = personal.First(c => c.ContainerType == ContainerTypes.Backpack);
        pockets.Items.Add(new InventoryItem
        {
            Id = Guid.NewGuid(),
            ContainerId = pockets.Id,
            ItemDefinitionId = ResourceDropRules.PlantFiberId,
            Quantity = 6,
            SlotIndex = 0,
            UpdatedAt = DateTime.UtcNow
        });
        backpack.Items.Add(new InventoryItem
        {
            Id = Guid.NewGuid(),
            ContainerId = backpack.Id,
            ItemDefinitionId = ResourceDropRules.CutWoodId,
            Quantity = 10,
            SlotIndex = 0,
            UpdatedAt = DateTime.UtcNow
        });

        const string conn = "bootstrap-bench";
        engine.LoadPersonalContainers(character.Id, personal);
        engine.EnterWorld(conn, character);

        Assert.True(engine.TryCraftRecipe(conn, "process-fiber-cordage", out var cordageStart));
        Assert.True(cordageStart.Success);
        for (var i = 0; i < 60; i++)
        {
            engine.StepOnce();
        }

        Assert.True(engine.TryCraftRecipe(conn, "process-fiber-cordage", out var cordage2));
        Assert.True(cordage2.Success);
        for (var i = 0; i < 60; i++)
        {
            engine.StepOnce();
        }

        Assert.True(engine.CountItemsInReach(conn, "cordage") >= 2);
        Assert.True(engine.TryCraftRecipe(conn, "combine-rough-workbench", out var benchStart));
        Assert.True(benchStart.Success);
        for (var i = 0; i < 80; i++)
        {
            engine.StepOnce();
        }

        Assert.Equal(1, engine.CountItemsInReach(conn, CraftStationKitCatalog.WorkbenchKitId));
    }
}
