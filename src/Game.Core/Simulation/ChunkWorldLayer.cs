using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Server-side continuous world layer: global XY / chunk lattice over zone-local authoring space.
/// ZoneId is a membership partition updated silently at abutting edges — never an XY teleport.
/// Phase 4: placements and edge links are mutable (admin nudge / walkable paint) with catalog defaults.
/// </summary>
public sealed class ChunkWorldLayer
{
    private readonly Dictionary<string, ZonePlacement> _placements;
    private readonly List<EdgeLink> _edges;
    private readonly object _editLock = new();

    public ChunkWorldLayer()
    {
        _placements = ZonePlacementCatalog.All.ToDictionary(
            p => p.ZoneId,
            p => p,
            StringComparer.OrdinalIgnoreCase);
        _edges = ZonePlacementCatalog.AllEdges.Select(e => e).ToList();
    }

    public IReadOnlyList<ZonePlacement> Placements
    {
        get
        {
            lock (_editLock)
            {
                return _placements.Values.OrderBy(p => p.ZoneId, StringComparer.OrdinalIgnoreCase).ToArray();
            }
        }
    }

    /// <summary>Clan triangle + rest-of-Valley edge links (admin map + silent membership + height bake).</summary>
    public IReadOnlyList<EdgeLink> EdgeLinks
    {
        get
        {
            lock (_editLock)
            {
                return _edges.ToArray();
            }
        }
    }

    public bool TryGetPlacement(string? zoneId, out ZonePlacement placement)
    {
        placement = null!;
        if (string.IsNullOrWhiteSpace(zoneId))
        {
            return false;
        }

        lock (_editLock)
        {
            return _placements.TryGetValue(zoneId.Trim(), out placement!);
        }
    }

    public ZonePlacement GetPlacement(string zoneId) =>
        TryGetPlacement(zoneId, out var p)
            ? p
            : throw new KeyNotFoundException($"No ZonePlacement for '{zoneId}'.");

    public bool TryGetEdge(string? label, out EdgeLink edge)
    {
        edge = null!;
        if (string.IsNullOrWhiteSpace(label))
        {
            return false;
        }

        lock (_editLock)
        {
            var found = _edges.FirstOrDefault(e =>
                string.Equals(e.Label, label.Trim(), StringComparison.OrdinalIgnoreCase));
            if (found is null)
            {
                return false;
            }

            edge = found;
            return true;
        }
    }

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
    /// Resolves zone membership underfoot. Shared AABB seams are disambiguated via EdgeLinks:
    /// off-seam → zone on that side by origin; on-seam → Floor if present else ZoneA (preserves
    /// clan-triangle Floor-owns-±80 and stub ZoneA-owns-inclusive behavior).
    /// </summary>
    public string? ResolveZone(float globalX, float globalY)
    {
        lock (_editLock)
        {
            var hits = new List<ZonePlacement>(2);
            foreach (var p in _placements.Values)
            {
                if (p.ContainsGlobal(globalX, globalY))
                {
                    hits.Add(p);
                }
            }

            if (hits.Count == 0)
            {
                return null;
            }

            if (hits.Count == 1)
            {
                return hits[0].ZoneId;
            }

            foreach (var link in _edges)
            {
                ZonePlacement? a = null;
                ZonePlacement? b = null;
                foreach (var h in hits)
                {
                    if (string.Equals(h.ZoneId, link.ZoneA, StringComparison.OrdinalIgnoreCase))
                    {
                        a = h;
                    }
                    else if (string.Equals(h.ZoneId, link.ZoneB, StringComparison.OrdinalIgnoreCase))
                    {
                        b = h;
                    }
                }

                if (a is null || b is null)
                {
                    continue;
                }

                return ResolveOnSharedEdge(link, a, b, globalX, globalY);
            }

            // Overlap without a recorded edge — prefer Floor, else stable zone id order.
            hits.Sort((x, y) =>
            {
                var floorBias = FloorBias(x.ZoneId).CompareTo(FloorBias(y.ZoneId));
                return floorBias != 0
                    ? floorBias
                    : string.Compare(x.ZoneId, y.ZoneId, StringComparison.OrdinalIgnoreCase);
            });
            return hits[0].ZoneId;
        }
    }

    private static int FloorBias(string zoneId) =>
        string.Equals(zoneId, SacredValleyZoneCatalog.Ids.Floor, StringComparison.OrdinalIgnoreCase)
            ? 0
            : 1;

    private static string ResolveOnSharedEdge(
        EdgeLink link,
        ZonePlacement a,
        ZonePlacement b,
        float globalX,
        float globalY)
    {
        const float eps = 1e-3f;
        if (link.IsHorizontal)
        {
            var seam = link.MinGY;
            if (globalY > seam + eps)
            {
                return a.OriginGY >= b.OriginGY ? a.ZoneId : b.ZoneId;
            }

            if (globalY < seam - eps)
            {
                return a.OriginGY < b.OriginGY ? a.ZoneId : b.ZoneId;
            }

            return InclusiveSeamOwner(a, b, link);
        }

        if (link.IsVertical)
        {
            var seam = link.MinGX;
            if (globalX > seam + eps)
            {
                return a.OriginGX >= b.OriginGX ? a.ZoneId : b.ZoneId;
            }

            if (globalX < seam - eps)
            {
                return a.OriginGX < b.OriginGX ? a.ZoneId : b.ZoneId;
            }

            return InclusiveSeamOwner(a, b, link);
        }

        return InclusiveSeamOwner(a, b, link);
    }

    /// <summary>
    /// On the exact seam line: Floor wins when present (clan triangle); otherwise EdgeLink.ZoneA
    /// (rest-of-Valley stubs authored with the clan/border owner as ZoneA).
    /// </summary>
    private static string InclusiveSeamOwner(ZonePlacement a, ZonePlacement b, EdgeLink link)
    {
        if (string.Equals(a.ZoneId, SacredValleyZoneCatalog.Ids.Floor, StringComparison.OrdinalIgnoreCase))
        {
            return a.ZoneId;
        }

        if (string.Equals(b.ZoneId, SacredValleyZoneCatalog.Ids.Floor, StringComparison.OrdinalIgnoreCase))
        {
            return b.ZoneId;
        }

        if (string.Equals(a.ZoneId, link.ZoneA, StringComparison.OrdinalIgnoreCase))
        {
            return a.ZoneId;
        }

        if (string.Equals(b.ZoneId, link.ZoneA, StringComparison.OrdinalIgnoreCase))
        {
            return b.ZoneId;
        }

        return a.ZoneId;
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

        lock (_editLock)
        {
            foreach (var link in _edges)
            {
                if (!link.IsWalkable)
                {
                    continue;
                }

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
    }

    /// <summary>Nudge a zone origin. Optionally shift every edge that touches the zone by the same delta.</summary>
    public bool SetPlacementOrigin(
        string zoneId,
        float originGX,
        float originGY,
        bool shiftLinkedEdges = true)
    {
        if (string.IsNullOrWhiteSpace(zoneId) ||
            float.IsNaN(originGX) || float.IsInfinity(originGX) ||
            float.IsNaN(originGY) || float.IsInfinity(originGY))
        {
            return false;
        }

        lock (_editLock)
        {
            if (!_placements.TryGetValue(zoneId.Trim(), out var existing))
            {
                return false;
            }

            var dx = originGX - existing.OriginGX;
            var dy = originGY - existing.OriginGY;
            _placements[existing.ZoneId] = existing with
            {
                OriginGX = originGX,
                OriginGY = originGY
            };

            if (shiftLinkedEdges && (MathF.Abs(dx) > 1e-6f || MathF.Abs(dy) > 1e-6f))
            {
                for (var i = 0; i < _edges.Count; i++)
                {
                    var e = _edges[i];
                    var touches =
                        string.Equals(e.ZoneA, existing.ZoneId, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(e.ZoneB, existing.ZoneId, StringComparison.OrdinalIgnoreCase);
                    if (touches)
                    {
                        _edges[i] = e.Shifted(dx, dy);
                    }
                }
            }

            return true;
        }
    }

    public bool NudgePlacement(string zoneId, float deltaGX, float deltaGY, bool shiftLinkedEdges = true)
    {
        if (!TryGetPlacement(zoneId, out var p))
        {
            return false;
        }

        return SetPlacementOrigin(zoneId, p.OriginGX + deltaGX, p.OriginGY + deltaGY, shiftLinkedEdges);
    }

    public bool UpdateEdge(
        string label,
        float minGX,
        float maxGX,
        float minGY,
        float maxGY,
        bool? isWalkable = null)
    {
        if (string.IsNullOrWhiteSpace(label) ||
            float.IsNaN(minGX) || float.IsNaN(maxGX) || float.IsNaN(minGY) || float.IsNaN(maxGY) ||
            float.IsInfinity(minGX) || float.IsInfinity(maxGX) || float.IsInfinity(minGY) || float.IsInfinity(maxGY))
        {
            return false;
        }

        lock (_editLock)
        {
            var idx = _edges.FindIndex(e =>
                string.Equals(e.Label, label.Trim(), StringComparison.OrdinalIgnoreCase));
            if (idx < 0)
            {
                return false;
            }

            var current = _edges[idx];
            _edges[idx] = current.WithBounds(minGX, maxGX, minGY, maxGY) with
            {
                IsWalkable = isWalkable ?? current.IsWalkable
            };
            return true;
        }
    }

    public bool NudgeEdge(string label, float deltaGX, float deltaGY)
    {
        if (!TryGetEdge(label, out var e))
        {
            return false;
        }

        return UpdateEdge(
            label,
            e.MinGX + deltaGX,
            e.MaxGX + deltaGX,
            e.MinGY + deltaGY,
            e.MaxGY + deltaGY,
            e.IsWalkable);
    }

    public bool SetEdgeWalkable(string label, bool isWalkable)
    {
        if (!TryGetEdge(label, out var e))
        {
            return false;
        }

        return UpdateEdge(label, e.MinGX, e.MaxGX, e.MinGY, e.MaxGY, isWalkable);
    }

    public void ResetToCatalog()
    {
        lock (_editLock)
        {
            _placements.Clear();
            foreach (var p in ZonePlacementCatalog.All)
            {
                _placements[p.ZoneId] = p;
            }

            _edges.Clear();
            _edges.AddRange(ZonePlacementCatalog.AllEdges);
        }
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
