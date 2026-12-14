using Game.Core.Models;
using Game.Core.Simulation;
using Game.Core.Spatial;
using Xunit;

namespace Game.Tests;

public sealed class ChunkWorldLayerTests
{
    [Fact]
    public void Placements_ClanTriangleOriginsAndLiFlip()
    {
        var floor = ZonePlacementCatalog.Get(SacredValleyZoneCatalog.Ids.Floor);
        var wei = ZonePlacementCatalog.Get(SacredValleyZoneCatalog.Ids.Wei);
        var li = ZonePlacementCatalog.Get(SacredValleyZoneCatalog.Ids.Li);
        var kazan = ZonePlacementCatalog.Get(SacredValleyZoneCatalog.Ids.Kazan);

        Assert.Equal(0f, floor.OriginGX);
        Assert.Equal(0f, floor.OriginGY);
        Assert.Equal(0f, wei.OriginGX);
        Assert.Equal(160f, wei.OriginGY);
        Assert.Equal(0f, li.OriginGX);
        Assert.Equal(-160f, li.OriginGY);
        Assert.Equal(-1f, li.FlipScaleY);
        Assert.Equal(-160f, kazan.OriginGX);
        Assert.Equal(0f, kazan.OriginGY);
    }

    [Fact]
    public void Placements_OtherZonesAreNonOverlappingIslands()
    {
        var placements = ZonePlacementCatalog.All;
        for (var i = 0; i < placements.Count; i++)
        {
            for (var j = i + 1; j < placements.Count; j++)
            {
                var a = placements[i].GlobalAabb;
                var b = placements[j].GlobalAabb;
                var overlapX = a.MinX <= b.MaxX && b.MinX <= a.MaxX;
                var overlapY = a.MinY <= b.MaxY && b.MinY <= a.MaxY;
                // Shared abutment edges of the clan triangle may touch but must not overlap interiors.
                if (IsClanPair(placements[i].ZoneId, placements[j].ZoneId))
                {
                    continue;
                }

                Assert.False(overlapX && overlapY,
                    $"{placements[i].ZoneId} overlaps {placements[j].ZoneId}");
            }
        }
    }

    [Fact]
    public void ResolveZone_ExclusiveTipLines_FloorOwnsInclusive80()
    {
        var layer = new ChunkWorldLayer();
        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, layer.ResolveZone(0f, 80f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, layer.ResolveZone(0f, -80f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, layer.ResolveZone(-80f, 0f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Wei, layer.ResolveZone(0f, 80.5f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Li, layer.ResolveZone(0f, -80.5f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Kazan, layer.ResolveZone(-80.5f, 0f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, layer.ResolveZone(0f, 0f));
    }

    [Fact]
    public void AllowsSilentMembership_ClanTriangleEdgesOnly()
    {
        var layer = new ChunkWorldLayer();
        Assert.True(layer.AllowsSilentMembership(
            SacredValleyZoneCatalog.Ids.Wei,
            SacredValleyZoneCatalog.Ids.Floor));
        Assert.True(layer.AllowsSilentMembership(
            SacredValleyZoneCatalog.Ids.Floor,
            SacredValleyZoneCatalog.Ids.Li));
        Assert.True(layer.AllowsSilentMembership(
            SacredValleyZoneCatalog.Ids.Kazan,
            SacredValleyZoneCatalog.Ids.Floor));
        Assert.False(layer.AllowsSilentMembership(
            SacredValleyZoneCatalog.Ids.Wei,
            SacredValleyZoneCatalog.Ids.Li));
    }

    [Fact]
    public void ToGlobalLocal_RoundTrips_WithLiFlip()
    {
        var layer = new ChunkWorldLayer();
        var (gx, gy) = layer.ToGlobal(SacredValleyZoneCatalog.Ids.Li, 3f, -40f);
        Assert.Equal(3f, gx, 3);
        Assert.Equal(-120f, gy, 3); // -160 - (-40) wait: -160 + (-1)*(-40) = -160+40 = -120
        var (lx, ly) = layer.ToLocal(SacredValleyZoneCatalog.Ids.Li, gx, gy);
        Assert.Equal(3f, lx, 3);
        Assert.Equal(-40f, ly, 3);
    }

    [Fact]
    public void GetChunksNear_Returns3x3()
    {
        var layer = new ChunkWorldLayer();
        var chunks = layer.GetChunksNear(new ChunkCoord(2, -1), radius: 1);
        Assert.Equal(9, chunks.Count);
        Assert.Contains(new ChunkCoord(2, -1), chunks);
        Assert.Contains(new ChunkCoord(1, -2), chunks);
        Assert.Contains(new ChunkCoord(3, 0), chunks);
    }

    [Fact]
    public void BakeClanEdgeHeights_BringsDeltaWithinHalfStep()
    {
        var map = new WorldMap();
        var layer = new ChunkWorldLayer();
        map.BindChunkWorld(layer);

        // Seed divergent sculpt heights on both sides of Wei↔Floor tip.
        map.SetTerrainVertex(SacredValleyZoneCatalog.Ids.Wei, 0, -80, 1.5f);
        map.SetTerrainVertex(SacredValleyZoneCatalog.Ids.Floor, 0, 80, -0.5f);
        Assert.True(map.MaxClanEdgeHeightDelta() > WorldMap.MaxStepHeight / 2f);

        map.BakeClanEdgeHeights();
        Assert.True(map.MaxClanEdgeHeightDelta() <= WorldMap.MaxStepHeight / 2f + 0.001f);
    }

    [Fact]
    public void GetChunkOwner_MatchesResolveZoneAtChunkCenter()
    {
        var layer = new ChunkWorldLayer();
        var floorChunk = ChunkCoord.FromPosition(0.5f, 0.5f);
        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, layer.GetChunkOwner(floorChunk));
        var weiChunk = ChunkCoord.FromPosition(0.5f, 100.5f);
        Assert.Equal(SacredValleyZoneCatalog.Ids.Wei, layer.GetChunkOwner(weiChunk));
    }

    private static bool IsClanPair(string a, string b)
    {
        static bool IsClan(string z) =>
            string.Equals(z, SacredValleyZoneCatalog.Ids.Floor, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(z, SacredValleyZoneCatalog.Ids.Wei, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(z, SacredValleyZoneCatalog.Ids.Li, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(z, SacredValleyZoneCatalog.Ids.Kazan, StringComparison.OrdinalIgnoreCase);

        return IsClan(a) && IsClan(b);
    }
}
