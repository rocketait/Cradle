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
    public void Placements_RestOfValleyStubOrigins_AbutClanTips()
    {
        var samara = ZonePlacementCatalog.Get(SacredValleyZoneCatalog.Ids.BorderSamara);
        var yoma = ZonePlacementCatalog.Get(SacredValleyZoneCatalog.Ids.BorderYoma);
        var festival = ZonePlacementCatalog.Get(SacredValleyZoneCatalog.Ids.SevenYearFestival);
        var greatfather = ZonePlacementCatalog.Get(SacredValleyZoneCatalog.Ids.BorderGreatfather);
        var venture = ZonePlacementCatalog.Get(SacredValleyZoneCatalog.Ids.BorderVenture);
        var hg = ZonePlacementCatalog.Get(SacredValleyZoneCatalog.Ids.HeavensGlory);
        var fl = ZonePlacementCatalog.Get(SacredValleyZoneCatalog.Ids.FallenLeaf);
        var hw = ZonePlacementCatalog.Get(SacredValleyZoneCatalog.Ids.HolyWind);
        var gs = ZonePlacementCatalog.Get(SacredValleyZoneCatalog.Ids.GoldenSword);

        Assert.Equal(120f, samara.OriginGX);
        Assert.Equal(160f, samara.OriginGY);
        Assert.True(samara.HasPolygon);
        Assert.True(samara.LocalReach >= ZonePlacementCatalog.StubLocalReach);
        Assert.Equal(-120f, yoma.OriginGX);
        Assert.Equal(160f, yoma.OriginGY);
        Assert.Equal(0f, festival.OriginGX);
        Assert.Equal(280f, festival.OriginGY);
        Assert.Equal(0f, greatfather.OriginGX);
        Assert.Equal(-280f, greatfather.OriginGY);
        Assert.Equal(-200f, venture.OriginGX);
        Assert.Equal(120f, venture.OriginGY);

        // School peaks sit beyond their borders.
        Assert.Equal(240f, hg.OriginGY);
        Assert.Equal(240f, fl.OriginGY);
        Assert.Equal(-360f, hw.OriginGY);
        Assert.Equal(200f, gs.OriginGY);
    }

    [Fact]
    public void Placements_NoDeepInteriorOverlap_EvenWhenEdgeLinked()
    {
        // Tessellation: zones may share EdgeLink boundary samples, but must not claim the same
        // interior (inset) points — otherwise chunk ownership / admin map is ambiguous.
        const float inset = 0.75f;
        var placements = ZonePlacementCatalog.All;
        for (var i = 0; i < placements.Count; i++)
        {
            for (var j = i + 1; j < placements.Count; j++)
            {
                var a = placements[i];
                var b = placements[j];
                var aa = a.GlobalAabb;
                var bb = b.GlobalAabb;
                if (aa.MinX >= bb.MaxX || bb.MinX >= aa.MaxX ||
                    aa.MinY >= bb.MaxY || bb.MinY >= aa.MaxY)
                {
                    continue;
                }

                var deepHits = 0;
                float? sampleX = null;
                float? sampleY = null;
                for (var gx = MathF.Max(aa.MinX, bb.MinX) + inset;
                     gx <= MathF.Min(aa.MaxX, bb.MaxX) - inset;
                     gx += 2f)
                {
                    for (var gy = MathF.Max(aa.MinY, bb.MinY) + inset;
                         gy <= MathF.Min(aa.MaxY, bb.MaxY) - inset;
                         gy += 2f)
                    {
                        if (!a.ContainsGlobal(gx, gy) || !b.ContainsGlobal(gx, gy))
                        {
                            continue;
                        }

                        // Ignore pure shared-boundary samples (both near an edge).
                        if (IsNearPolygonBoundary(a, gx, gy, inset) ||
                            IsNearPolygonBoundary(b, gx, gy, inset))
                        {
                            continue;
                        }

                        deepHits++;
                        sampleX ??= gx;
                        sampleY ??= gy;
                    }
                }

                Assert.True(
                    deepHits == 0,
                    $"{a.ZoneId} interior-overlaps {b.ZoneId} ({deepHits} samples, e.g. ({sampleX},{sampleY}))");
            }
        }
    }

    private static bool IsNearPolygonBoundary(ZonePlacement placement, float gx, float gy, float eps)
    {
        var ring = placement.GlobalPolygon;
        return PolygonMath.IsOnBoundary(ring, gx, gy, eps);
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
    public void ResolveZone_StubPadsBeyondClanTips()
    {
        var layer = new ChunkWorldLayer();
        Assert.Equal(SacredValleyZoneCatalog.Ids.BorderSamara, layer.ResolveZone(81f, 160f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Wei, layer.ResolveZone(80f, 160f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.HeavensGlory, layer.ResolveZone(120f, 201f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.BorderSamara, layer.ResolveZone(120f, 200f));

        Assert.Equal(SacredValleyZoneCatalog.Ids.BorderYoma, layer.ResolveZone(-81f, 160f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.FallenLeaf, layer.ResolveZone(-120f, 201f));

        Assert.Equal(SacredValleyZoneCatalog.Ids.SevenYearFestival, layer.ResolveZone(0f, 241f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Wei, layer.ResolveZone(0f, 240f));

        Assert.Equal(SacredValleyZoneCatalog.Ids.BorderGreatfather, layer.ResolveZone(0f, -241f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Li, layer.ResolveZone(0f, -240f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.HolyWind, layer.ResolveZone(0f, -321f));

        Assert.Equal(SacredValleyZoneCatalog.Ids.BorderVenture, layer.ResolveZone(-200f, 81f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Kazan, layer.ResolveZone(-200f, 80f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.GoldenSword, layer.ResolveZone(-200f, 161f));

        Assert.Equal(SacredValleyZoneCatalog.Ids.Center, layer.ResolveZone(81f, 0f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, layer.ResolveZone(80f, 0f));
    }

    [Fact]
    public void AllowsSilentMembership_ClanAndRestOfValleyEdges()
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

        Assert.True(layer.AllowsSilentMembership(
            SacredValleyZoneCatalog.Ids.Wei,
            SacredValleyZoneCatalog.Ids.BorderSamara));
        Assert.True(layer.AllowsSilentMembership(
            SacredValleyZoneCatalog.Ids.BorderSamara,
            SacredValleyZoneCatalog.Ids.HeavensGlory));
        Assert.True(layer.AllowsSilentMembership(
            SacredValleyZoneCatalog.Ids.Wei,
            SacredValleyZoneCatalog.Ids.SevenYearFestival));
        Assert.True(layer.AllowsSilentMembership(
            SacredValleyZoneCatalog.Ids.Li,
            SacredValleyZoneCatalog.Ids.BorderGreatfather));
        Assert.True(layer.AllowsSilentMembership(
            SacredValleyZoneCatalog.Ids.Kazan,
            SacredValleyZoneCatalog.Ids.BorderVenture));
        Assert.False(layer.AllowsSilentMembership(
            SacredValleyZoneCatalog.Ids.Floor,
            SacredValleyZoneCatalog.Ids.SevenYearFestival));
        Assert.True(layer.AllowsSilentMembership(
            SacredValleyZoneCatalog.Ids.Floor,
            SacredValleyZoneCatalog.Ids.BorderSamara));
        Assert.True(layer.AllowsSilentMembership(
            SacredValleyZoneCatalog.Ids.Floor,
            SacredValleyZoneCatalog.Ids.BorderYoma));
        Assert.False(layer.AllowsSilentMembership(
            SacredValleyZoneCatalog.Ids.Li,
            SacredValleyZoneCatalog.Ids.BorderVenture));
    }

    [Fact]
    public void ResolveZone_FormerDiagonalVoids_NowOwned()
    {
        var layer = new ChunkWorldLayer();
        // Former AABB voids NE/NW of Floor toward Samara/Yoma south faces.
        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, layer.ResolveZone(95f, 100f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, layer.ResolveZone(-95f, 100f));
        // Floor NW reaches Venture east seam; Center meets Floor at y=80.
        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, layer.ResolveZone(-140f, 100f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, layer.ResolveZone(140f, 100f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Center, layer.ResolveZone(90f, 50f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Center, layer.ResolveZone(140f, 75f));
        // School / border columns fill former black corridors.
        Assert.Equal(SacredValleyZoneCatalog.Ids.BorderYoma, layer.ResolveZone(-165f, 160f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.FallenLeaf, layer.ResolveZone(-100f, 250f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.HeavensGlory, layer.ResolveZone(90f, 250f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.SevenYearFestival, layer.ResolveZone(60f, 280f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.BorderGreatfather, layer.ResolveZone(70f, -280f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.HeavensGlory, layer.ResolveZone(120f, 250f));
    }

    [Fact]
    public void Placements_ValleySpine_HasNoDeepInteriorVoids()
    {
        // Connected valley footprint (clan spine + border/school columns) should not leave
        // black gaps between pads — every interior sample resolves to exactly one zone.
        var samples = new (float X, float Y)[]
        {
            (-200f, 100f), (-200f, 180f), (-140f, 140f), (-140f, 220f),
            (-100f, 100f), (-100f, 180f), (-40f, 280f), (40f, 280f),
            (100f, 180f), (100f, 250f), (140f, 90f), (140f, 40f),
            (0f, -280f), (0f, -360f), (-200f, 40f), (60f, -280f),
        };

        foreach (var (x, y) in samples)
        {
            var hits = ZonePlacementCatalog.All.Count(p => p.ContainsGlobal(x, y));
            Assert.True(hits >= 1, $"Expected coverage at ({x},{y}) but found {hits} owners");
            Assert.True(hits <= 1 || IsNearAnyEdge(x, y),
                $"Ambiguous multi-owner interior at ({x},{y}) hits={hits}");
        }
    }

    private static bool IsNearAnyEdge(float gx, float gy)
    {
        const float eps = 1.5f;
        foreach (var link in ZonePlacementCatalog.AllEdges)
        {
            if (gx < link.MinGX - eps || gx > link.MaxGX + eps ||
                gy < link.MinGY - eps || gy > link.MaxGY + eps)
            {
                continue;
            }

            return true;
        }

        return false;
    }

    [Fact]
    public void Placements_AllHavePolygons_ForAdminMap()
    {
        Assert.All(ZonePlacementCatalog.All, p =>
        {
            Assert.True(p.HasPolygon);
            Assert.True(p.GlobalPolygon.Count >= 3);
        });
    }

    [Fact]
    public void MountainRings_PassAtEdgeLink_Walkable_RidgeBlocked()
    {
        var map = new WorldMap();
        var layer = new ChunkWorldLayer();
        map.BindChunkWorld(layer);
        var rings = SacredValleyMountainRingCatalog.BuildAllMountainRingVertices();
        Assert.NotEmpty(rings);
        foreach (var v in rings)
        {
            map.SetTerrainVertex(v.ZoneId, v.VertexX, v.VertexY, v.Z);
        }

        // Wei–Floor tip pass should remain standable near the road mouth.
        Assert.True(map.CanStandAtGlobal(0f, 80f, 0f, out _), "EdgeLink pass at Wei–Floor should stay walkable.");

        // Any high Wei ridge sample that only Wei owns should block standing from valley Z.
        var wei = ZonePlacementCatalog.Get(SacredValleyZoneCatalog.Ids.Wei);
        var crest = rings
            .Where(v =>
                string.Equals(v.ZoneId, SacredValleyZoneCatalog.Ids.Wei, StringComparison.OrdinalIgnoreCase) &&
                v.Z >= SacredValleyMountainRingCatalog.RidgeInnerZ + 0.6f)
            .Select(v =>
            {
                var gx = wei.ToGlobalX(v.VertexX);
                var gy = wei.ToGlobalY(v.VertexY);
                return (V: v, GX: gx, GY: gy);
            })
            .Where(t => ZonePlacementCatalog.All.Count(p => p.ContainsGlobal(t.GX, t.GY)) == 1)
            .OrderByDescending(t => t.V.Z)
            .FirstOrDefault();
        Assert.True(crest.V is not null, "Expected at least one Wei-exclusive mountain crest vertex.");
        Assert.False(
            map.CanStandAtGlobal(crest.GX, crest.GY, 0.2f, out _),
            $"Expected ridge crest at ({crest.GX},{crest.GY}) Z={crest.V.Z} to block standing from valley floor.");
    }

    [Fact]
    public void EdgeLinks_RestOfValleyVisibleAlongsideClanTriangle()
    {
        var layer = new ChunkWorldLayer();
        Assert.Equal(
            ZonePlacementCatalog.ClanTriangleEdges.Count + ZonePlacementCatalog.RestOfValleyEdges.Count,
            layer.EdgeLinks.Count);
        Assert.Contains(layer.EdgeLinks, e => e.Label == "Wei-Floor");
        Assert.Contains(layer.EdgeLinks, e => e.Label == "Wei-Samara");
        Assert.Contains(layer.EdgeLinks, e => e.Label == "Wei-Festival");
        Assert.Contains(layer.EdgeLinks, e => e.Label == "Samara-HeavensGlory");
        Assert.Contains(layer.EdgeLinks, e => e.Label == "Li-Greatfather");
        Assert.Contains(layer.EdgeLinks, e => e.Label == "Kazan-Venture");
    }

    [Fact]
    public void ToGlobalLocal_RoundTrips_WithLiFlip()
    {
        var layer = new ChunkWorldLayer();
        var (gx, gy) = layer.ToGlobal(SacredValleyZoneCatalog.Ids.Li, 3f, -40f);
        Assert.Equal(3f, gx, 3);
        Assert.Equal(-120f, gy, 3); // -160 + (-1)*(-40) = -120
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
    public void BakeEdgeHeights_RestOfValleyLinksWithinHalfStep()
    {
        var map = new WorldMap();
        var layer = new ChunkWorldLayer();
        map.BindChunkWorld(layer);

        // Divergent heights on Wei↔Samara and Samara↔HeavensGlory seams.
        map.SetTerrainVertex(SacredValleyZoneCatalog.Ids.Wei, 80, 0, 1.2f);
        map.SetTerrainVertex(SacredValleyZoneCatalog.Ids.BorderSamara, -40, 0, -0.8f);
        map.SetTerrainVertex(SacredValleyZoneCatalog.Ids.BorderSamara, 0, 40, 0.9f);
        map.SetTerrainVertex(SacredValleyZoneCatalog.Ids.HeavensGlory, 0, -40, -0.4f);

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
        var samaraChunk = ChunkCoord.FromPosition(100.5f, 160.5f);
        Assert.Equal(SacredValleyZoneCatalog.Ids.BorderSamara, layer.GetChunkOwner(samaraChunk));
    }

    [Fact]
    public void Phase4_BlockEdge_DisablesSilentMembership_ButKeepsClanResolve()
    {
        var layer = new ChunkWorldLayer();
        Assert.True(layer.SetEdgeWalkable("Wei-Floor", false));
        Assert.False(layer.AllowsSilentMembership(
            SacredValleyZoneCatalog.Ids.Wei,
            SacredValleyZoneCatalog.Ids.Floor));
        // Other clan edges still walkable.
        Assert.True(layer.AllowsSilentMembership(
            SacredValleyZoneCatalog.Ids.Li,
            SacredValleyZoneCatalog.Ids.Floor));
        // ResolveZone exclusive seams unchanged.
        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, layer.ResolveZone(0f, 80f));
        Assert.Equal(SacredValleyZoneCatalog.Ids.Wei, layer.ResolveZone(0f, 80.5f));
    }

    [Fact]
    public void Phase4_NudgeStubOrigin_ShiftsLinkedEdge()
    {
        var layer = new ChunkWorldLayer();
        Assert.True(layer.NudgePlacement(SacredValleyZoneCatalog.Ids.BorderSamara, 2f, 0f, shiftLinkedEdges: true));
        Assert.True(layer.TryGetPlacement(SacredValleyZoneCatalog.Ids.BorderSamara, out var samara));
        Assert.Equal(122f, samara.OriginGX, 3);
        Assert.True(layer.TryGetEdge("Wei-Samara", out var edge));
        Assert.Equal(82f, edge.MinGX, 3);
        Assert.Equal(82f, edge.MaxGX, 3);
    }

    [Fact]
    public void Phase4_EditStore_RoundTripsOverrides()
    {
        var layer = new ChunkWorldLayer();
        Assert.True(layer.NudgePlacement(SacredValleyZoneCatalog.Ids.FallenLeaf, 0f, 3f, shiftLinkedEdges: false));
        Assert.True(layer.SetEdgeWalkable("Yoma-FallenLeaf", false));
        var configs = ChunkWorldEditStore.ToConfigDictionary(layer.Placements, layer.EdgeLinks);
        Assert.Contains(configs.Keys, k => k.Contains("FallenLeaf", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(configs.Keys, k => k.Contains("Yoma-FallenLeaf", StringComparison.OrdinalIgnoreCase));

        var restored = new ChunkWorldLayer();
        ChunkWorldEditStore.ApplyToLayer(restored, configs);
        Assert.True(restored.TryGetPlacement(SacredValleyZoneCatalog.Ids.FallenLeaf, out var fl));
        Assert.Equal(243f, fl.OriginGY, 3);
        Assert.True(restored.TryGetEdge("Yoma-FallenLeaf", out var edge));
        Assert.False(edge.IsWalkable);
        // Clan triangle defaults untouched.
        Assert.Equal(SacredValleyZoneCatalog.Ids.Floor, restored.ResolveZone(0f, 80f));
        Assert.True(restored.AllowsSilentMembership(
            SacredValleyZoneCatalog.Ids.Wei,
            SacredValleyZoneCatalog.Ids.Floor));
    }

    [Fact]
    public void Phase4_SampleEdgeHeightDeltas_ReturnsPoints()
    {
        var map = new WorldMap();
        var layer = new ChunkWorldLayer();
        map.BindChunkWorld(layer);
        var samples = map.SampleEdgeHeightDeltas("Wei-Floor");
        Assert.NotEmpty(samples);
        Assert.All(samples, s => Assert.Equal("Wei-Floor", s.Label));
    }

}
