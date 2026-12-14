using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Server-side continuous world layer: global XY / chunk lattice over zone-local authoring space.
/// ZoneId is a membership partition updated silently at abutting edges — never an XY teleport.
/// </summary>
public sealed class ChunkWorldLayer
{
    public IReadOnlyList<ZonePlacement> Placements => ZonePlacementCatalog.All;

    public IReadOnlyList<EdgeLink> EdgeLinks => ZonePlacementCatalog.ClanTriangleEdges;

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

        foreach (var placement in Placements)
        {
            if (string.Equals(placement.ZoneId, SacredValleyZoneCatalog.Ids.Wei, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(placement.ZoneId, SacredValleyZoneCatalog.Ids.Li, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(placement.ZoneId, SacredValleyZoneCatalog.Ids.Kazan, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(placement.ZoneId, SacredValleyZoneCatalog.Ids.Floor, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (placement.ContainsGlobal(globalX, globalY))
            {
                return placement.ZoneId;
            }
        }

        return null;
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

        foreach (var link in EdgeLinks)
        {
            var ab =
                string.Equals(link.ZoneA, fromZoneId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(link.ZoneB, toZoneId, StringComparison.OrdinalIgnoreCase);
            var ba =
                string.Equals(link.ZoneB, fromZoneId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(link.ZoneA, toZoneId, StringComparison.OrdinalIgnoreCase);
            if (ab || ba)
            {
                return true;
            }
        }

        return false;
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
