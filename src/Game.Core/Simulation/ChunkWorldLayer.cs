using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Server-side continuous world layer: global XY / chunk lattice over zone-local authoring space.
/// ZoneId is a membership partition updated silently at abutting edges — never an XY teleport.
/// </summary>
public sealed class ChunkWorldLayer
{
    public IReadOnlyList<ZonePlacement> Placements => ZonePlacementCatalog.All;

    /// <summary>Clan triangle + rest-of-Valley edge links (admin map + silent membership + height bake).</summary>
    public IReadOnlyList<EdgeLink> EdgeLinks => ZonePlacementCatalog.AllEdges;

    public bool TryGetPlacement(string? zoneId, out ZonePlacement placement) =>
        ZonePlacementCatalog.TryGet(zoneId, out placement);

    public ZonePlacement GetPlacement(string zoneId) => ZonePlacementCatalog.Get(zoneId);

    public (float X, float Y) ToGlobal(string zoneId, float localX, float localY)
    {
        var p = GetPlacement(zoneId);
        return (p.ToGlobalX(localX), p.ToGlobalY(localY));
    }

    public (float X, float Y) ToLocal(string zoneId, float globalX, float globalY)
    {
        var p = GetPlacement(zoneId);
        return (p.ToLocalX(globalX), p.ToLocalY(globalY));
    }

    /// <summary>
    /// Resolves zone membership underfoot. Clan triangle tip lines are exclusive:
    /// Floor owns gx/gy = ±80 inclusive; Wei gy&gt;80; Li gy&lt;-80; Kazan gx&lt;-80.
    /// Stub pads use exclusive inequalities on the clan-facing seam so shared AABB edges have one owner.
    /// </summary>
    public string? ResolveZone(float globalX, float globalY)
    {
        if (ZonePlacementCatalog.TryGet(SacredValleyZoneCatalog.Ids.Wei, out var wei) &&
            wei.ContainsGlobal(globalX, globalY) &&
            globalY > 80f)
        {
            return wei.ZoneId;
        }

        if (ZonePlacementCatalog.TryGet(SacredValleyZoneCatalog.Ids.Li, out var li) &&
            li.ContainsGlobal(globalX, globalY) &&
            globalY < -80f)
        {
            return li.ZoneId;
        }

        if (ZonePlacementCatalog.TryGet(SacredValleyZoneCatalog.Ids.Kazan, out var kazan) &&
            kazan.ContainsGlobal(globalX, globalY) &&
            globalX < -80f)
        {
            return kazan.ZoneId;
        }

        if (ZonePlacementCatalog.TryGet(SacredValleyZoneCatalog.Ids.Floor, out var floor) &&
            floor.ContainsGlobal(globalX, globalY))
        {
            return floor.ZoneId;
        }

        // Stub pads beyond clan tips. Exclusive inequalities keep seam lines on the clan/border owner.
        if (TryStub(SacredValleyZoneCatalog.Ids.BorderSamara, globalX, globalY, gxMinExclusive: 80f) is { } samara)
        {
            return samara;
        }

        if (TryStub(SacredValleyZoneCatalog.Ids.BorderYoma, globalX, globalY, gxMaxExclusive: -80f) is { } yoma)
        {
            return yoma;
        }

        if (TryStub(SacredValleyZoneCatalog.Ids.BorderGreatfather, globalX, globalY, gyMaxExclusive: -240f) is { } greatfather)
        {
            return greatfather;
        }

        if (TryStub(SacredValleyZoneCatalog.Ids.BorderVenture, globalX, globalY, gyMinExclusive: 80f) is { } venture)
        {
            return venture;
        }

        if (TryStub(SacredValleyZoneCatalog.Ids.HeavensGlory, globalX, globalY, gyMinExclusive: 200f) is { } hg)
        {
            return hg;
        }

        if (TryStub(SacredValleyZoneCatalog.Ids.FallenLeaf, globalX, globalY, gyMinExclusive: 200f) is { } fl)
        {
            return fl;
        }

        if (TryStub(SacredValleyZoneCatalog.Ids.HolyWind, globalX, globalY, gyMaxExclusive: -320f) is { } hw)
        {
            return hw;
        }

        if (TryStub(SacredValleyZoneCatalog.Ids.GoldenSword, globalX, globalY, gyMinExclusive: 160f) is { } gs)
        {
            return gs;
        }

        if (TryStub(SacredValleyZoneCatalog.Ids.SevenYearFestival, globalX, globalY, gyMinExclusive: 240f) is { } festival)
        {
            return festival;
        }

        if (TryStub(SacredValleyZoneCatalog.Ids.Center, globalX, globalY, gxMinExclusive: 80f) is { } center)
        {
            return center;
        }

        return null;
    }

    private static string? TryStub(
        string zoneId,
        float globalX,
        float globalY,
        float? gxMinExclusive = null,
        float? gxMaxExclusive = null,
        float? gyMinExclusive = null,
        float? gyMaxExclusive = null)
    {
        if (!ZonePlacementCatalog.TryGet(zoneId, out var placement) ||
            !placement.ContainsGlobal(globalX, globalY))
        {
            return null;
        }

        if (gxMinExclusive is float minX && globalX <= minX)
        {
            return null;
        }

        if (gxMaxExclusive is float maxX && globalX >= maxX)
        {
            return null;
        }

        if (gyMinExclusive is float minY && globalY <= minY)
        {
            return null;
        }

        if (gyMaxExclusive is float maxY && globalY >= maxY)
        {
            return null;
        }

        return placement.ZoneId;
    }

    public bool AllowsSilentMembership(string? fromZoneId, string? toZoneId)
    {
        if (string.IsNullOrWhiteSpace(fromZoneId) || string.IsNullOrWhiteSpace(toZoneId))
        {
            return false;
        }

        if (string.Equals(fromZoneId, toZoneId, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return ZonePlacementCatalog.AreEdgeLinked(fromZoneId, toZoneId);
    }

    public IReadOnlyList<ChunkCoord> GetChunksNear(ChunkCoord center, int radius = 1)
    {
        var list = new List<ChunkCoord>((radius * 2 + 1) * (radius * 2 + 1));
        for (var dy = -radius; dy <= radius; dy++)
        {
            for (var dx = -radius; dx <= radius; dx++)
            {
                list.Add(new ChunkCoord(center.X + dx, center.Y + dy));
            }
        }

        return list;
    }

    public string? GetChunkOwner(ChunkCoord chunk)
    {
        var cx = chunk.X * ChunkCoord.ChunkSize + ChunkCoord.ChunkSize * 0.5f;
        var cy = chunk.Y * ChunkCoord.ChunkSize + ChunkCoord.ChunkSize * 0.5f;
        return ResolveZone(cx, cy);
    }
}
