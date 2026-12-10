namespace Game.Core.Spatial;

/// <summary>
/// In-memory spatial index grouping active player connections by logical ZoneId and ChunkCoord
/// for fast 3x3 chunk neighborhood visibility queries.
/// Callers (such as <see cref="Simulation.TickEngine"/>) are responsible for thread synchronization.
/// </summary>
public sealed class SpatialGrid
{
    private readonly Dictionary<string, Dictionary<ChunkCoord, HashSet<string>>> _zones =
        new(StringComparer.Ordinal);

    public void Add(string zoneId, ChunkCoord chunk, string connectionId)
    {
        if (!_zones.TryGetValue(zoneId, out var chunks))
        {
            chunks = new Dictionary<ChunkCoord, HashSet<string>>();
            _zones[zoneId] = chunks;
        }

        if (!chunks.TryGetValue(chunk, out var occupants))
        {
            occupants = new HashSet<string>(StringComparer.Ordinal);
            chunks[chunk] = occupants;
        }

        occupants.Add(connectionId);
    }

    public void Move(string zoneId, ChunkCoord fromChunk, ChunkCoord toChunk, string connectionId)
    {
        if (fromChunk == toChunk)
        {
            return;
        }

        Remove(zoneId, fromChunk, connectionId);
        Add(zoneId, toChunk, connectionId);
    }

    public void Remove(string zoneId, ChunkCoord chunk, string connectionId)
    {
        if (!_zones.TryGetValue(zoneId, out var chunks) ||
            !chunks.TryGetValue(chunk, out var occupants))
        {
            return;
        }

        occupants.Remove(connectionId);
        if (occupants.Count == 0)
        {
            chunks.Remove(chunk);
        }

        if (chunks.Count == 0)
        {
            _zones.Remove(zoneId);
        }
    }

    /// <summary>
    /// Returns all connection IDs occupying chunks within <paramref name="radius"/> of <paramref name="center"/>
    /// (radius = 1 queries the 3x3 chunk neighborhood).
    /// </summary>
    public List<string> GetNearbyConnections(string zoneId, ChunkCoord center, int radius = 1)
    {
        var results = new List<string>();
        if (!_zones.TryGetValue(zoneId, out var chunks))
        {
            return results;
        }

        for (var dy = -radius; dy <= radius; dy++)
        {
            for (var dx = -radius; dx <= radius; dx++)
            {
                var probe = new ChunkCoord(center.X + dx, center.Y + dy);
                if (chunks.TryGetValue(probe, out var occupants))
                {
                    results.AddRange(occupants);
                }
            }
        }

        return results;
    }
}
