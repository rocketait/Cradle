using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class ResourceNodeTests
{
    [Fact]
    public void BrokenStructuresAndNaturalProps_DropMaterialsForRepair()
    {
        var tree = ResourceDropRules.GetDrops(WorldTileTypes.Tree, 5, 3);
        Assert.Contains(tree, d => d.ItemId == ResourceDropRules.CutWoodId && d.Quantity >= 2);

        var rock = ResourceDropRules.GetDrops(WorldTileTypes.Rock, 4, 5);
        Assert.Contains(rock, d => d.ItemId == ResourceDropRules.RoughStoneId && d.Quantity >= 2);

        var boulder = ResourceDropRules.GetDrops(WorldTileTypes.Boulder, 14, 6);
        Assert.Contains(boulder, d => d.ItemId == ResourceDropRules.RoughStoneId && d.Quantity >= 4);

        Assert.Equal(ResourceDropRules.CutWoodId, Assert.Single(ResourceDropRules.GetDrops(WorldTileTypes.WoodWall, 1, 1)).ItemId);
        Assert.Equal(2, Assert.Single(ResourceDropRules.GetDrops(WorldTileTypes.WoodWall, 1, 1)).Quantity);
        Assert.Equal(ResourceDropRules.RoughStoneId, Assert.Single(ResourceDropRules.GetDrops(WorldTileTypes.StoneWall, 1, 1)).ItemId);
        Assert.Equal(2, Assert.Single(ResourceDropRules.GetDrops(WorldTileTypes.StoneWall, 1, 1)).Quantity);

        Assert.True(ResourceDropRules.CanRepair(WorldTileTypes.WoodWall, ResourceDropRules.CutWoodId));
        Assert.False(ResourceDropRules.CanRepair(WorldTileTypes.WoodWall, ResourceDropRules.RoughStoneId));
        Assert.True(ResourceDropRules.CanRepair(WorldTileTypes.StoneWall, ResourceDropRules.RoughStoneId));
        Assert.Null(ResourceDropRules.MaterialForStructure(WorldTileTypes.Tree));
    }

    [Fact]
    public void PreferredAspect_AddsHarvestBonus_FireTurnsWoodIntoCharcoal()
    {
        const int x = 5, y = 3;
        var baseTree = Assert.Single(ResourceDropRules.GetDrops(WorldTileTypes.Tree, x, y));
        var swordTree = Assert.Single(ResourceDropRules.GetDrops(WorldTileTypes.Tree, x, y, AuraAspects.Sword));
        var fireTree = Assert.Single(ResourceDropRules.GetDrops(WorldTileTypes.Tree, x, y, AuraAspects.Fire));
        var windTree = Assert.Single(ResourceDropRules.GetDrops(WorldTileTypes.Tree, x, y, AuraAspects.Wind));

        Assert.Equal(ResourceDropRules.CutWoodId, baseTree.ItemId);
        Assert.Equal(baseTree.Quantity, windTree.Quantity);
        Assert.Equal(ResourceDropRules.CutWoodId, swordTree.ItemId);
        Assert.Equal(baseTree.Quantity + ResourceDropRules.PreferredHarvestBonus, swordTree.Quantity);

        Assert.Equal(ResourceDropRules.CharcoalId, fireTree.ItemId);
        Assert.Equal(baseTree.Quantity, fireTree.Quantity);
        Assert.DoesNotContain(
            ResourceDropRules.GetDrops(WorldTileTypes.Tree, x, y, AuraAspects.Fire),
            d => d.ItemId == ResourceDropRules.CutWoodId);

        var baseRock = Assert.Single(ResourceDropRules.GetDrops(WorldTileTypes.Rock, 4, 5));
        var earthRock = Assert.Single(ResourceDropRules.GetDrops(WorldTileTypes.Rock, 4, 5, AuraAspects.Earth));
        var fireRock = Assert.Single(ResourceDropRules.GetDrops(WorldTileTypes.Rock, 4, 5, AuraAspects.Fire));
        Assert.Equal(ResourceDropRules.RoughStoneId, earthRock.ItemId);
        Assert.Equal(baseRock.Quantity + ResourceDropRules.PreferredHarvestBonus, earthRock.Quantity);
        Assert.Equal(baseRock.Quantity, fireRock.Quantity);

        var fireBush = Assert.Single(ResourceDropRules.GetDrops(WorldTileTypes.Bush, 1, 1, AuraAspects.Fire));
        Assert.Equal(ResourceDropRules.CharcoalId, fireBush.ItemId);

        var fireWall = Assert.Single(ResourceDropRules.GetDrops(WorldTileTypes.WoodWall, 1, 1, AuraAspects.Fire));
        Assert.Equal(ResourceDropRules.CharcoalId, fireWall.ItemId);
        Assert.Equal(2, fireWall.Quantity);
    }

    [Fact]
    public void BreakingATree_SpawnsCutWood_AndWoodRepairsAWall()
    {
        var map = new WorldMap();
        map.SetTile("StartingValley_Center", 2, 0, 0f, WorldTileTypes.Tree, health: 25f, maxHealth: 260f);
        map.SetTile("StartingValley_Center", 0, 2, 0f, WorldTileTypes.WoodWall, health: 40f, maxHealth: 180f);
        var engine = new TickEngine(tickRatePerSecond: 30, worldMap: map);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());

        var woodcutter = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Woodcutter",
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
        engine.EnterWorld("conn-chop", woodcutter);
        engine.SetPlayerInput("conn-chop", new MovementInput(1f, 0f));
        engine.StepOnce();
        engine.SetPlayerInput("conn-chop", MovementInput.Zero);

        for (var cast = 0; cast < 3 && TreeStillStanding(map); cast++)
        {
            Assert.True(engine.TryCastStriker("conn-chop", out _, out var castMessage), castMessage);
            for (var i = 0; i < 25; i++)
            {
                engine.StepOnce();
            }
        }

        Assert.False(TreeStillStanding(map));
        // Loot prefers bags / hitching hauler via IInventoryAccess.TryDeposit (may not leave a ground pile).
        Assert.True(
            engine.CountItemsInReach("conn-chop", ResourceDropRules.CutWoodId) >= 2,
            "Expected Cut Wood deposited into bags or nearby piles after felling.");

        Assert.True(engine.TryGrantItemToCharacter(
            woodcutter.Id,
            ResourceDropRules.CutWoodId,
            1,
            null,
            out var grantMessage,
            out _));
        Assert.True(engine.TryGrantItemToCharacter(
            woodcutter.Id,
            ResourceDropRules.IronHammerId,
            1,
            null,
            out _,
            out _));

        var inv = engine.GetCharacterInventory("conn-chop")!;
        var backpack = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Backpack);
        var hammer = Assert.Single(backpack.Items, i => i.ItemDefinitionId == ResourceDropRules.IronHammerId);
        Assert.True(engine.TryEquipItem("conn-chop", backpack.ContainerId, hammer.ItemId, out var equip, out _));
        Assert.True(equip.Success, equip.Message);

        Assert.True(engine.TryRepairStructure(
            "conn-chop",
            0,
            2,
            0f,
            out var repair,
            out _,
            out var repairedImmediate));
        Assert.True(repair.Success, repair.Message);
        Assert.Null(repairedImmediate);
        Assert.Contains("Repairing", repair.Message, StringComparison.OrdinalIgnoreCase);

        var casting = engine.BuildWorldSnapshotForConnection("conn-chop")!.SelfCore!;
        Assert.True(casting.RepairCastRemaining > 0f);
        Assert.Contains(WorldTileTypes.WoodWall, casting.RepairCastLabel, StringComparison.OrdinalIgnoreCase);

        var healthBefore = map.GetTilesInRadius("StartingValley_Center", 0.5f, 2.5f, 0f, 0.2f, 0.2f)
            .Single(t => t.TileX == 0 && t.TileY == 2)
            .Health;

        // Advance past the ~2.2s repair cast.
        for (var i = 0; i < 90; i++)
        {
            engine.StepOnce();
        }

        var repaired = map.GetTilesInRadius("StartingValley_Center", 0.5f, 2.5f, 0f, 0.2f, 0.2f)
            .Single(t => t.TileX == 0 && t.TileY == 2);
        Assert.True(
            repaired.Health >= healthBefore + ResourceDropRules.RepairHealthPerItem - 0.1f,
            grantMessage);
        Assert.Equal(0f, engine.BuildWorldSnapshotForConnection("conn-chop")!.SelfCore!.RepairCastRemaining);
    }

    [Fact]
    public void IronHammer_RepairAbility_RequiresEquipAndSpendsMaterialAfterCast()
    {
        var map = new WorldMap();
        map.SetTile("StartingValley_Center", 0, 1, 0f, WorldTileTypes.StoneWall, health: 50f, maxHealth: 220f);
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());

        var player = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Carpenter",
            Stage = "Copper",
            CoreDensity = 120f,
            ZoneId = "StartingValley_Center",
            X = 0.5f,
            Y = 0.5f,
            Z = 0f
        };
        engine.LoadPersonalContainers(player.Id, InventoryRules.BuildDefaultPersonalContainers(player.Id));
        engine.EnterWorld("conn-hammer", player);

        var inv = engine.GetCharacterInventory("conn-hammer")!;
        var backpack = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Backpack);
        var hammer = Assert.Single(backpack.Items, i => i.ItemDefinitionId == ResourceDropRules.IronHammerId);
        Assert.Contains(hammer.Actions, a => a.Kind == ItemActionKinds.Repair && a.CastSeconds > 0f);

        Assert.True(engine.TryGrantItemToCharacter(player.Id, ResourceDropRules.RoughStoneId, 2, null, out _, out _));

        // Hotbar Repair fails until the hammer is equipped.
        Assert.False(engine.TryUseItemAction(
            "conn-hammer",
            backpack.ContainerId,
            hammer.ItemId,
            "repair",
            out var locked,
            out _,
            out _));
        Assert.Contains("Equip", locked.Message, StringComparison.OrdinalIgnoreCase);

        Assert.True(engine.TryEquipItem("conn-hammer", backpack.ContainerId, hammer.ItemId, out _, out _));
        var equipment = Assert.Single(
            engine.GetCharacterInventory("conn-hammer")!.Containers,
            c => c.ContainerType == ContainerTypes.Equipment);
        var equipped = Assert.Single(equipment.Items);

        engine.SetPlayerInput("conn-hammer", new MovementInput(0f, 1f));
        engine.StepOnce();
        engine.SetPlayerInput("conn-hammer", MovementInput.Zero);

        Assert.True(engine.TryUseItemAction(
            "conn-hammer",
            equipment.ContainerId,
            equipped.ItemId,
            "repair",
            out var started,
            out _,
            out _));
        Assert.True(started.Success, started.Message);

        var stoneBefore = engine.GetCharacterInventory("conn-hammer")!
            .Containers.SelectMany(c => c.Items)
            .Where(i => i.ItemDefinitionId == ResourceDropRules.RoughStoneId)
            .Sum(i => i.Quantity);

        for (var i = 0; i < 60; i++)
        {
            engine.StepOnce();
        }

        var wall = map.GetTilesInRadius("StartingValley_Center", 0.5f, 1.5f, 0f, 0.2f, 0.2f)
            .Single(t => t.TileX == 0 && t.TileY == 1);
        Assert.True(wall.Health >= 50f + ResourceDropRules.RepairHealthPerItem - 0.1f);

        var stoneAfter = engine.GetCharacterInventory("conn-hammer")!
            .Containers.SelectMany(c => c.Items)
            .Where(i => i.ItemDefinitionId == ResourceDropRules.RoughStoneId)
            .Sum(i => i.Quantity);
        Assert.Equal(stoneBefore - 1, stoneAfter);
    }

    [Fact]
    public void Repair_SpendsStoneFromHitchingCart()
    {
        var map = new WorldMap();
        // Damaged wall beside the starter Merchant Hand Cart (-3.5, 2.0).
        map.SetTile("StartingValley_Center", -4, 2, 0f, WorldTileTypes.StoneWall, health: 40f, maxHealth: 220f);
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        engine.LoadItemCatalog(InventoryRules.BuildStarterItemDefinitions());
        engine.LoadWorldContainers(InventoryRules.BuildStarterWorldContainers("StartingValley_Center"));

        var player = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Hauler",
            Stage = "Copper",
            CoreDensity = 120f,
            ZoneId = "StartingValley_Center",
            X = -3.5f,
            Y = 2.0f,
            Z = 0f
        };
        engine.LoadPersonalContainers(player.Id, InventoryRules.BuildDefaultPersonalContainers(player.Id));
        engine.EnterWorld("conn-cart-repair", player);

        var inv = engine.GetCharacterInventory("conn-cart-repair")!;
        var cart = Assert.Single(inv.Containers, c => c.ContainerType == ContainerTypes.Cart);
        Assert.True(engine.TryToggleContainerFollow("conn-cart-repair", cart.ContainerId, out var hitch, out _));
        Assert.True(hitch.Success, hitch.Message);
        Assert.True(engine.TryGrantItemToCharacter(
            player.Id,
            ResourceDropRules.RoughStoneId,
            2,
            cart.ContainerId,
            out _,
            out _));

        Assert.DoesNotContain(
            engine.GetCharacterInventory("conn-cart-repair")!.Containers
                .Where(c => c.ContainerType is not (ContainerTypes.Cart or ContainerTypes.PackAnimal))
                .SelectMany(c => c.Items),
            i => i.ItemDefinitionId == ResourceDropRules.RoughStoneId);

        var backpack = Assert.Single(
            engine.GetCharacterInventory("conn-cart-repair")!.Containers,
            c => c.ContainerType == ContainerTypes.Backpack);
        var hammer = Assert.Single(backpack.Items, i => i.ItemDefinitionId == ResourceDropRules.IronHammerId);
        Assert.True(engine.TryEquipItem("conn-cart-repair", backpack.ContainerId, hammer.ItemId, out _, out _));

        Assert.True(engine.TryRepairStructure(
            "conn-cart-repair",
            -4,
            2,
            0f,
            out var started,
            out _,
            out _));
        Assert.True(started.Success, started.Message);

        for (var i = 0; i < 80; i++)
        {
            engine.StepOnce();
        }

        var wall = map.GetTilesInRadius("StartingValley_Center", -3.5f, 2.5f, 0f, 0.2f, 0.2f)
            .Single(t => t.TileX == -4 && t.TileY == 2);
        Assert.True(wall.Health >= 40f + ResourceDropRules.RepairHealthPerItem - 0.1f);

        var cartStone = engine.GetCharacterInventory("conn-cart-repair")!.Containers
            .Where(c => c.ContainerId == cart.ContainerId)
            .SelectMany(c => c.Items)
            .Where(i => i.ItemDefinitionId == ResourceDropRules.RoughStoneId)
            .Sum(i => i.Quantity);
        Assert.Equal(1, cartStone);
    }

    [Fact]
    public void TreesAndRocks_BlockMovement()
    {
        var map = new WorldMap();
        map.SetTile("StartingValley_Center", 2, 0, 0f, WorldTileTypes.Tree);
        map.SetTile("StartingValley_Center", 0, 2, 0f, WorldTileTypes.Rock);

        float x = 1.5f, y = 0.5f, z = 0f;
        for (var i = 0; i < 30; i++)
        {
            (x, y, z) = map.ResolveMovement("StartingValley_Center", x, y, z, x + 0.1f, y);
        }

        Assert.True(x < 1.9f, $"Expected the tree to stop eastward movement (x={x:F2}).");

        x = 0.5f;
        y = 1.5f;
        for (var i = 0; i < 30; i++)
        {
            (x, y, z) = map.ResolveMovement("StartingValley_Center", x, y, z, x, y + 0.1f);
        }

        Assert.True(y < 1.9f, $"Expected the rock to stop southward movement (y={y:F2}).");
    }

    private static bool TreeStillStanding(WorldMap map) =>
        map.GetTilesInRadius("StartingValley_Center", 2.5f, 0.5f, 0f, 0.2f, 1f)
            .Any(t => t.TileX == 2 && t.TileY == 0 && t.TileType == WorldTileTypes.Tree);
}
