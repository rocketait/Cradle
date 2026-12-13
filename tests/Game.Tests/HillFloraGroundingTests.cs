using Game.Core.Models;
using Game.Core.Spatial;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class HillFloraGroundingTests
{
    [Fact]
    public void ResolveGroundedPropZ_LiftsLegacyFlatZFloraOntoHills()
    {
        const float hillZ = 1.85f;

        Assert.Equal(hillZ, WorldTileTypes.ResolveGroundedPropZ(WorldTileTypes.Tree, 0f, hillZ), 3);
        Assert.Equal(hillZ, WorldTileTypes.ResolveGroundedPropZ(WorldTileTypes.Rock, 0f, hillZ), 3);
        Assert.Equal(hillZ, WorldTileTypes.ResolveGroundedPropZ(WorldTileTypes.Herb, 0f, hillZ), 3);
        // Legacy quarter-step flats (and AuraTree / sacred flora) also ground onto hills.
        Assert.Equal(hillZ, WorldTileTypes.ResolveGroundedPropZ(WorldTileTypes.Tree, 0.25f, hillZ), 3);
        Assert.Equal(hillZ, WorldTileTypes.ResolveGroundedPropZ(WorldTileTypes.AuraTree, 0f, hillZ), 3);

        // Flush props already near the surface stay glued to continuous terrain height.
        Assert.Equal(hillZ, WorldTileTypes.ResolveGroundedPropZ(WorldTileTypes.Bush, 1.75f, hillZ), 3);

        // Legacy Z=0 over a terrain basin (negative heightfield) must ground — not float as a roof.
        const float basinZ = -1.45f;
        Assert.Equal(basinZ, WorldTileTypes.ResolveGroundedPropZ(WorldTileTypes.Tree, 0f, basinZ), 3);
        Assert.Equal(basinZ, WorldTileTypes.ResolveGroundedPropZ(WorldTileTypes.AuraTree, 0.25f, basinZ), 3);

        // Roof / platform plants keep their elevated Z.
        Assert.Equal(2f, WorldTileTypes.ResolveGroundedPropZ(WorldTileTypes.Flower, 2f, 0f), 3);

        // True cellar flora stays underground.
        Assert.Equal(-1f, WorldTileTypes.ResolveGroundedPropZ(WorldTileTypes.Vine, -1f, 0f), 3);

        // Non-props are unchanged (snapped).
        Assert.Equal(0f, WorldTileTypes.ResolveGroundedPropZ(WorldTileTypes.StoneFloor, 0f, hillZ), 3);
    }

    [Fact]
    public void CanStandAt_BlocksLegacyZ0TreeInTerrainBasin()
    {
        var map = new WorldMap();
        // Known Wei basin cell on the base heightfield (NW fringe; same Z=0-over-basin bug as SW sculpted bowls).
        const string zone = "SacredValley_Wei";
        const int basinX = -14;
        const int basinY = 26;
        var basinZ = map.GetTerrainHeight(zone, basinX + 0.5f, basinY + 0.5f);
        Assert.True(basinZ < -0.4f, $"Expected negative basin under ({basinX},{basinY}), got {basinZ}");

        map.SetTile(zone, basinX, basinY, 0f, WorldTileTypes.Tree);

        // Player standing on the basin surface must collide with the legacy Z=0 tree.
        Assert.False(map.CanStandAt(zone, basinX + 0.5f, basinY + 0.5f, basinZ, out _));
        // And GetPropWorldZ must report the basin, not the floating roof at Z=0.
        var tile = map.GetTile(zone, basinX, basinY, 0f);
        Assert.NotNull(tile);
        Assert.Equal(basinZ, map.GetPropWorldZ(tile!), 3);
    }

    [Fact]
    public void GetTilesInRadius_FindsLegacyZ0HillFloraWhenStandingOnTerrain()
    {
        var map = new WorldMap();
        // Far enough from the Sacred Valley clearing that the heightfield is already elevated.
        const int tx = 18;
        const int ty = 12;
        var hillZ = map.GetTerrainHeight("StartingValley_Center", tx + 0.5f, ty + 0.5f);
        Assert.True(hillZ > 0.15f, $"Expected natural hill under ({tx},{ty}), got {hillZ}");

        // Legacy SQL-style row: natural prop stored at Z=0 while sitting on a hillside.
        map.SetTile("StartingValley_Center", tx, ty, 0f, WorldTileTypes.Tree);
        var stored = map.GetTile("StartingValley_Center", tx, ty, 0f);
        Assert.NotNull(stored);
        Assert.Equal(0f, stored!.Z);
        Assert.Equal(hillZ, map.GetPropWorldZ(stored), 3);

        // Valley-floor Z no longer falsely matches hill flora via the stored Z=0 key.
        Assert.DoesNotContain(
            map.GetTilesInRadius("StartingValley_Center", tx + 0.5f, ty + 0.5f, 0f, 0.85f),
            t => t.TileType == WorldTileTypes.Tree && t.TileX == tx && t.TileY == ty);

        // Standing on the hillside (player Z ≈ terrain) must still reach the tree for chop/combat.
        var hits = map.GetTilesInRadius("StartingValley_Center", tx + 0.5f, ty + 0.5f, hillZ, 1.2f);
        Assert.Contains(hits, t => t.TileType == WorldTileTypes.Tree && t.TileX == tx && t.TileY == ty);
    }

    [Fact]
    public void StarterResourceNodes_SeedAtTerrainHeightNotAlwaysZero()
    {
        var nodes = WorldMap.BuildStarterResourceNodes("StartingValley_Center");
        Assert.Contains(nodes, n => n.TileType == WorldTileTypes.Tree);

        var anyElevated = false;
        foreach (var node in nodes)
        {
            var ground = TerrainHeightmap.EvaluateBaseZ("StartingValley_Center", node.TileX + 0.5f, node.TileY + 0.5f);
            var expected = WorldTileTypes.SnapZ(WorldTileTypes.ResolveGroundedPropZ(node.TileType, 0f, ground));
            Assert.Equal(expected, node.Z);

            if (ground > 0.15f)
            {
                anyElevated = true;
                Assert.True(node.Z > 0.01f, $"{node.TileType} at ({node.TileX},{node.TileY}) should not stay at Z=0 on a hill.");
            }
        }

        Assert.True(anyElevated, "Starter flora set should include at least one hill placement.");
    }

    [Fact]
    public void SetWorldTile_NaturalProp_CanGroundOntoHillWhenAdminPlacesAtFlatZ()
    {
        var map = new WorldMap();
        const int tx = 22;
        const int ty = 14;
        var hillZ = map.GetTerrainHeight("StartingValley_Center", tx + 0.5f, ty + 0.5f);
        Assert.True(hillZ > 0.15f);

        var engine = new TickEngine(tickRatePerSecond: 10, worldMap: map);
        var placeZ = WorldTileTypes.SnapZ(
            WorldTileTypes.ResolveGroundedPropZ(WorldTileTypes.Rock, 0f, hillZ));
        var placed = engine.SetWorldTile("StartingValley_Center", tx, ty, placeZ, WorldTileTypes.Rock);
        Assert.NotNull(placed);
        Assert.Equal(placeZ, placed!.Z);

        var hits = map.GetTilesInRadius("StartingValley_Center", tx + 0.5f, ty + 0.5f, hillZ, 1.0f);
        Assert.Contains(hits, t => t.TileType == WorldTileTypes.Rock);
    }
}
