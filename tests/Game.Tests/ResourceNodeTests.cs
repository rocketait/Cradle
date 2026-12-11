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
            CoreAspect = AuraAspects.Fire,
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
        var snap = engine.BuildWorldSnapshotForConnection("conn-chop");
        Assert.NotNull(snap);
        Assert.Contains(
            snap!.WorldContainers ?? [],
            c => c.ItemDefinitionId == ResourceDropRules.CutWoodId && c.Quantity >= 2);

        Assert.True(engine.TryGrantItemToCharacter(
            woodcutter.Id,
            ResourceDropRules.CutWoodId,
            1,
            null,
            out var grantMessage,
            out _));
        Assert.True(engine.TryRepairStructure(
            "conn-chop",
            0,
            2,
            0f,
            out var repair,
            out _,
            out var repaired));
        Assert.True(repair.Success, repair.Message);
        Assert.NotNull(repaired);
        Assert.True(repaired!.Health >= 40f + ResourceDropRules.RepairHealthPerItem - 0.1f, grantMessage);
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
