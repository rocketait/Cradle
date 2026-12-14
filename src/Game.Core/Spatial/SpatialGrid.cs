namespace Game.Core.Spatial;

/// <summary>
/// In-memory spatial index grouping active player connections by global <see cref="ChunkCoord"/>
/// for fast 3x3 chunk neighborhood visibility queries.
/// Callers (such as <see cref="Simulation.TickEngine"/>) are responsible for thread synchronization.
/// </summary>
public sealed class SpatialGrid
{
    private readonly Dictionary<ChunkCoord, HashSet<string>> _chunks = new();

    public void Add(ChunkCoord chunk, string connectionId)
    {
        if (!_chunks.TryGetValue(chunk, out var occupants))
        {
            occupants = new HashSet<string>(StringComparer.Ordinal);
            _chunks[chunk] = occupants;
        }

        occupants.Add(connectionId);
    }

    public void Move(ChunkCoord fromChunk, ChunkCoord toChunk, string connectionId)
    {
        if (fromChunk == toChunk)
        {
            return;
        }

        Remove(fromChunk, connectionId);
        Add(toChunk, connectionId);
    }

    public void Remove(ChunkCoord chunk, string connectionId)
    {
        if (!_chunks.TryGetValue(chunk, out var occupants))
        {
            return;
        }

        occupants.Remove(connectionId);
        if (occupants.Count == 0)
        {
            _chunks.Remove(chunk);
        }
    }

    /// <summary>
    /// Returns all connection IDs occupying chunks within <paramref name="radius"/> of <paramref name="center"/>
    /// (radius = 1 queries the 3x3 chunk neighborhood).
    /// </summary>
    public List<string> GetNearbyConnections(ChunkCoord center, int radius = 1)
    {
        var results = new List<string>();
        for (var dy = -radius; dy <= radius; dy++)
        {
            for (var dx = -radius; dx <= radius; dx++)
            {
                var probe = new ChunkCoord(center.X + dx, center.Y + dy);
                if (_chunks.TryGetValue(probe, out var occupants))
                {
                    results.AddRange(occupants);
                }
            }
        }

        return results;
    }

    // --- Zone-tagged overloads kept for call-site compatibility (zone is ignored; index is global). ---

    public void Add(string zoneId, ChunkCoord chunk, string connectionId) =>
        Add(chunk, connectionId);

    public void Move(string zoneId, ChunkCoord fromChunk, ChunkCoord toChunk, string connectionId) =>
        Move(fromChunk, toChunk, connectionId);

    public void Remove(string zoneId, ChunkCoord chunk, string connectionId) =>
        Remove(chunk, connectionId);

    public List<string> GetNearbyConnections(string zoneId, ChunkCoord center, int radius = 1) =>
        GetNearbyConnections(center, radius);
}
