using Game.Core.Models;
using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Mountain rings as real impassable borders: sculpted terrain ridges along each zone's outer
/// polygon, with pass notches at walkable EdgeLinks so roads stay traversable.
/// Schools get enclosed bowls — only the south approach stays open.
/// </summary>
public static class SacredValleyMountainRingCatalog
{
    public const string SeedFlag = "ValleyMountainRingsV1Seeded";

    /// <summary>Ridge crest height — steep enough that MaxWalkableSlope blocks the flanks.</summary>
    public const float RidgeCrestZ = 3.15f;

    /// <summary>Inner terrace height just inside the crest (walkable valley floor side).</summary>
    public const float RidgeInnerZ = 1.35f;

    /// <summary>How far inward from the perimeter to drop the ramp (tiles).</summary>
    public const float RidgeWidth = 3f;

    /// <summary>Skip mountain verts within this distance of a walkable EdgeLink midpoint (pass).</summary>
    public const float PassHalfWidth = 14f;

    public static IReadOnlyList<TerrainVertex> BuildAllMountainRingVertices()
    {
        var byKey = new Dictionary<(string ZoneId, int X, int Y), TerrainVertex>(
            capacity: 8192);
        var walkablePasses = ZonePlacementCatalog.AllEdges
            .Where(e => e.IsWalkable)
            .ToArray();

        foreach (var placement in ZonePlacementCatalog.All)
        {
            var ring = placement.GlobalPolygon;
            if (ring.Count < 3)
            {
                continue;
            }

            var isSchool = IsSchool(placement.ZoneId);
            var perimeter = PolygonMath.SamplePerimeter(ring, spacing: 1f);
            foreach (var (gx, gy) in perimeter)
            {
                if (IsNearPass(gx, gy, walkablePasses, PassHalfWidth))
                {
                    continue;
                }

                // Schools: keep a wider south neck open (approach from border).
                if (isSchool && IsSchoolSouthNeck(placement, gx, gy))
                {
                    continue;
                }

                // Crest on the perimeter.
                Upsert(byKey, placement.ZoneId, placement, gx, gy, RidgeCrestZ);

                // Inward ramp samples (toward zone origin) so slope exceeds MaxWalkableSlope.
                var ox = placement.OriginGX;
                var oy = placement.OriginGY;
                var dx = ox - gx;
                var dy = oy - gy;
                var len = MathF.Sqrt(dx * dx + dy * dy);
                if (len < 0.5f)
                {
                    continue;
                }

                var ux = dx / len;
                var uy = dy / len;
                for (var step = 1; step <= 3; step++)
                {
                    var t = step / 3f;
                    var ix = gx + ux * RidgeWidth * t;
                    var iy = gy + uy * RidgeWidth * t;
                    if (!placement.ContainsGlobal(ix, iy))
                    {
                        continue;
                    }

                    if (IsNearPass(ix, iy, walkablePasses, PassHalfWidth * 0.85f))
                    {
                        continue;
                    }

                    var z = RidgeCrestZ + (RidgeInnerZ - RidgeCrestZ) * t;
                    Upsert(byKey, placement.ZoneId, placement, ix, iy, z);
                }

                // Outward shelf (still inside polygon when lobe is thick) — higher to form cliff face.
                var oxOut = gx - ux * 1.25f;
                var oyOut = gy - uy * 1.25f;
                if (placement.ContainsGlobal(oxOut, oyOut) &&
                    !IsNearPass(oxOut, oyOut, walkablePasses, PassHalfWidth))
                {
                    Upsert(byKey, placement.ZoneId, placement, oxOut, oyOut, RidgeCrestZ + 0.35f);
                }
            }
        }

        // Carve walkable corridors along every EdgeLink so tip roads are never raised by ridge bleed.
        foreach (var link in walkablePasses)
        {
            CarvePassCorridor(byKey, link);
        }

        return byKey.Values.ToArray();
    }

    private static void CarvePassCorridor(
        Dictionary<(string ZoneId, int X, int Y), TerrainVertex> byKey,
        EdgeLink link)
    {
        if (!ZonePlacementCatalog.TryGet(link.ZoneA, out var placeA) ||
            !ZonePlacementCatalog.TryGet(link.ZoneB, out var placeB))
        {
            return;
        }

        const float corridorHalf = 10f;
        const float flatZ = 0.15f;
        var samples = new List<(float X, float Y)>();
        if (link.IsHorizontal)
        {
            for (var gx = link.MinGX - corridorHalf; gx <= link.MaxGX + corridorHalf; gx += 1f)
            {
                for (var gy = link.MinGY - 2f; gy <= link.MaxGY + 2f; gy += 1f)
                {
                    samples.Add((gx, gy));
                }
            }
        }
        else if (link.IsVertical)
        {
            for (var gy = link.MinGY - corridorHalf; gy <= link.MaxGY + corridorHalf; gy += 1f)
            {
                for (var gx = link.MinGX - 2f; gx <= link.MaxGX + 2f; gx += 1f)
                {
                    samples.Add((gx, gy));
                }
            }
        }
        else
        {
            samples.Add((link.MidGX, link.MidGY));
        }

        foreach (var (gx, gy) in samples)
        {
            FlattenNear(byKey, placeA, gx, gy, flatZ);
            FlattenNear(byKey, placeB, gx, gy, flatZ);
        }
    }

    private static void FlattenNear(
        Dictionary<(string ZoneId, int X, int Y), TerrainVertex> byKey,
        ZonePlacement placement,
        float globalX,
        float globalY,
        float flatZ)
    {
        if (!placement.ContainsGlobal(globalX, globalY))
        {
            return;
        }

        var lx = (int)MathF.Round(placement.ToLocalX(globalX));
        var ly = (int)MathF.Round(placement.ToLocalY(globalY));
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                var key = (placement.ZoneId, lx + dx, ly + dy);
                byKey[key] = new TerrainVertex
                {
                    Id = Guid.NewGuid(),
                    ZoneId = placement.ZoneId,
                    VertexX = lx + dx,
                    VertexY = ly + dy,
                    Z = flatZ,
                    UpdatedAt = DateTime.UtcNow
                };
            }
        }
    }

    private static bool IsSchool(string zoneId) =>
        string.Equals(zoneId, SacredValleyZoneCatalog.Ids.HeavensGlory, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(zoneId, SacredValleyZoneCatalog.Ids.FallenLeaf, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(zoneId, SacredValleyZoneCatalog.Ids.HolyWind, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(zoneId, SacredValleyZoneCatalog.Ids.GoldenSword, StringComparison.OrdinalIgnoreCase);

    /// <summary>Open the south neck of school bowls (toward their border pad).</summary>
    private static bool IsSchoolSouthNeck(ZonePlacement placement, float gx, float gy)
    {
        var ly = placement.ToLocalY(gy);
        var lx = placement.ToLocalX(gx);
        // South approach is local Y near LocalMinY with |X| modest.
        return ly <= placement.LocalMinY + 8f && MathF.Abs(lx) <= 22f;
    }

    private static bool IsNearPass(
        float gx,
        float gy,
        IReadOnlyList<EdgeLink> passes,
        float halfWidth)
    {
        foreach (var link in passes)
        {
            // Capsule around the whole EdgeLink segment (not just midpoint) so tips stay open.
            var dist = PolygonMath.PointSegmentDistance(
                gx, gy, link.MinGX, link.MinGY, link.MaxGX, link.MaxGY);
            if (dist <= halfWidth)
            {
                return true;
            }
        }

        return false;
    }

    private static void Upsert(
        Dictionary<(string ZoneId, int X, int Y), TerrainVertex> byKey,
        string zoneId,
        ZonePlacement placement,
        float globalX,
        float globalY,
        float z)
    {
        if (!placement.ContainsGlobal(globalX, globalY))
        {
            return;
        }

        var lx = placement.ToLocalX(globalX);
        var ly = placement.ToLocalY(globalY);
        var vx = (int)MathF.Round(lx);
        var vy = (int)MathF.Round(ly);
        var key = (zoneId, vx, vy);
        var clamped = Math.Clamp(z, TerrainHeightmap.MinSculptedZ, TerrainHeightmap.MaxSculptedZ);
        if (byKey.TryGetValue(key, out var existing) && existing.Z >= clamped)
        {
            return;
        }

        byKey[key] = new TerrainVertex
        {
            Id = Guid.NewGuid(),
            ZoneId = zoneId,
            VertexX = vx,
            VertexY = vy,
            Z = MathF.Round(clamped, 3),
            UpdatedAt = DateTime.UtcNow
        };
    }
}
