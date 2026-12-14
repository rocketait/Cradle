using Game.Core.Models;
using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Server-authoritative 3D (X, Y, Z) tile map holding walls, floors, railings, and directional stair ramps.
/// Supports continuous Z elevation, smooth wall-sliding collision, automatic stair-ramp climbing,
/// wall-aware Striker ray clipping, and fast 3x3 chunk spatial queries. Zero global static state.
/// </summary>
public sealed class WorldMap
{
    public const float PlayerRadius = 0.28f;
    public const float MaxStepHeight = 0.44f;
    public const float MaxWalkableSlope = 0.88f;

    private readonly record struct TileKey(string ZoneId, int TileX, int TileY, int ZKey);
    private readonly record struct ColumnKey(string ZoneId, int TileX, int TileY);
    private readonly record struct VertexKey(string ZoneId, int VertexX, int VertexY);
    private readonly record struct ZoneChunkKey(string ZoneId, ChunkCoord Chunk);

    private readonly Dictionary<TileKey, WorldTile> _tiles = new();
    private readonly Dictionary<ColumnKey, List<WorldTile>> _columns = new();
    private readonly Dictionary<ZoneChunkKey, HashSet<TileKey>> _chunkIndex = new();
    private readonly Dictionary<ChunkCoord, HashSet<TileKey>> _globalTileChunkIndex = new();
    private readonly Dictionary<VertexKey, TerrainVertex> _terrainVertices = new();
    private readonly Dictionary<ZoneChunkKey, HashSet<VertexKey>> _terrainChunkIndex = new();
    private readonly Dictionary<ChunkCoord, HashSet<VertexKey>> _globalTerrainChunkIndex = new();
    private readonly Dictionary<VertexKey, float> _terrainDurability = new();
    private ChunkWorldLayer? _chunkWorld;
    private float _wallHealthMultiplier = 1.0f;
    private float _groundHealth = CombatRules.DefaultTerrainVertexMaxHealth;

    public int TileCount => _tiles.Count;
    public int TerrainVertexCount => _terrainVertices.Count;
    public ChunkWorldLayer? ChunkWorld => _chunkWorld;

    /// <summary>
    /// Binds the continuous chunk world layer and rebuilds global chunk indexes for already-loaded content.
    /// </summary>
    public void BindChunkWorld(ChunkWorldLayer layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        _chunkWorld = layer;
        RebuildGlobalIndexes();
        BakeClanEdgeHeights();
    }

    private void RebuildGlobalIndexes()
    {
        _globalTileChunkIndex.Clear();
        _globalTerrainChunkIndex.Clear();
        if (_chunkWorld is null)
        {
            return;
        }

        foreach (var key in _tiles.Keys)
        {
            IndexGlobalTile(key);
        }

        foreach (var key in _terrainVertices.Keys)
        {
            IndexGlobalTerrain(key);
        }
    }

    private bool TryGlobalTileChunk(string zoneId, int tileX, int tileY, out ChunkCoord chunk)
    {
        chunk = default;
        if (_chunkWorld is null || !_chunkWorld.TryGetPlacement(zoneId, out var placement))
        {
            return false;
        }

        var gx = placement.ToGlobalTileX(tileX);
        var gy = placement.ToGlobalTileY(tileY);
        chunk = ChunkCoord.FromPosition(gx + 0.5f, gy + 0.5f);
        return true;
    }

    private bool TryGlobalVertexChunk(string zoneId, int vertexX, int vertexY, out ChunkCoord chunk)
    {
        chunk = default;
        if (_chunkWorld is null || !_chunkWorld.TryGetPlacement(zoneId, out var placement))
        {
            return false;
        }

        var gx = (int)MathF.Round(placement.ToGlobalX(vertexX));
        var gy = (int)MathF.Round(placement.ToGlobalY(vertexY));
        chunk = ChunkCoord.FromPosition(gx, gy);
        return true;
    }

    private void IndexGlobalTile(TileKey key)
    {
        if (!TryGlobalTileChunk(key.ZoneId, key.TileX, key.TileY, out var chunk))
        {
            return;
        }

        if (!_globalTileChunkIndex.TryGetValue(chunk, out var set))
        {
            set = new HashSet<TileKey>();
            _globalTileChunkIndex[chunk] = set;
        }

        set.Add(key);
    }

    private void UnindexGlobalTile(TileKey key)
    {
        if (!TryGlobalTileChunk(key.ZoneId, key.TileX, key.TileY, out var chunk))
        {
            return;
        }

        if (_globalTileChunkIndex.TryGetValue(chunk, out var set))
        {
            set.Remove(key);
            if (set.Count == 0)
            {
                _globalTileChunkIndex.Remove(chunk);
            }
        }
    }

    private void IndexGlobalTerrain(VertexKey key)
    {
        if (!TryGlobalVertexChunk(key.ZoneId, key.VertexX, key.VertexY, out var chunk))
        {
            return;
        }

        if (!_globalTerrainChunkIndex.TryGetValue(chunk, out var set))
        {
            set = new HashSet<VertexKey>();
            _globalTerrainChunkIndex[chunk] = set;
        }

        set.Add(key);
    }

    private void UnindexGlobalTerrain(VertexKey key)
    {
        if (!TryGlobalVertexChunk(key.ZoneId, key.VertexX, key.VertexY, out var chunk))
        {
            return;
        }

        if (_globalTerrainChunkIndex.TryGetValue(chunk, out var set))
        {
            set.Remove(key);
            if (set.Count == 0)
            {
                _globalTerrainChunkIndex.Remove(chunk);
            }
        }
    }

    /// <summary>
    /// Live-updates structure and terrain durability tuning. Rescales all placed tiles' MaxHealth
    /// proportionally (preserving current damage %) and updates terrain vertex durability caps.
    /// </summary>
    public void ApplyHealthTuning(float wallHealthMultiplier, float groundHealth)
    {
        var nextWallMult = Math.Clamp(wallHealthMultiplier, 0.05f, 100f);
        var nextGroundHp = Math.Clamp(groundHealth, 1f, 50000f);

        _wallHealthMultiplier = nextWallMult;
        foreach (var tile in _tiles.Values)
        {
            var nextMax = MathF.Max(10f, MathF.Round(WorldTileTypes.GetDefaultMaxHealth(tile.TileType) * _wallHealthMultiplier, 1));
            if (MathF.Abs(tile.MaxHealth - nextMax) > 0.05f)
            {
                var hpRatio = tile.MaxHealth > 0f ? Math.Clamp(tile.Health / tile.MaxHealth, 0f, 1f) : 1f;
                tile.MaxHealth = nextMax;
                tile.Health = MathF.Max(1f, MathF.Round(nextMax * hpRatio, 1));
            }
        }

        if (MathF.Abs(nextGroundHp - _groundHealth) > 0.01f)
        {
            var prevGroundHp = _groundHealth;
            _groundHealth = nextGroundHp;
            foreach (var key in _terrainDurability.Keys.ToArray())
            {
                var ratio = prevGroundHp > 0f ? Math.Clamp(_terrainDurability[key] / prevGroundHp, 0f, 1f) : 1f;
                _terrainDurability[key] = MathF.Max(1f, MathF.Round(_groundHealth * ratio, 1));
            }
        }
    }

    public void LoadTiles(IEnumerable<WorldTile> tiles)
    {
        _tiles.Clear();
        _columns.Clear();
        _chunkIndex.Clear();
        _globalTileChunkIndex.Clear();

        foreach (var tile in tiles)
        {
            SetTile(tile.ZoneId, tile.TileX, tile.TileY, tile.Z, tile.TileType, tile.Id, tile.UpdatedAt, tile.Health, tile.MaxHealth);
        }

        if (_chunkWorld is not null)
        {
            BakeClanEdgeHeights();
        }
    }

    public WorldTile? SetTile(
        string zoneId,
        int tileX,
        int tileY,
        float z,
        string tileType,
        Guid? id = null,
        DateTime? updatedAt = null,
        float? health = null,
        float? maxHealth = null)
    {
        var normalizedZone = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        var snappedZ = WorldTileTypes.SnapZ(z);
        var zKey = WorldTileTypes.ToZKey(snappedZ);
        var normalizedType = WorldTileTypes.Normalize(tileType);
        var key = new TileKey(normalizedZone, tileX, tileY, zKey);

        if (normalizedType == WorldTileTypes.Empty)
        {
            RemoveTileInternal(key);
            return null;
        }

        var defaultMaxHp = MathF.Max(10f, MathF.Round(WorldTileTypes.GetDefaultMaxHealth(normalizedType) * _wallHealthMultiplier, 1));
        var resolvedMaxHp = maxHealth is > 0f ? maxHealth.Value : defaultMaxHp;
        var resolvedHp = health is > 0f ? MathF.Min(resolvedMaxHp, health.Value) : resolvedMaxHp;

        if (_tiles.TryGetValue(key, out var existing))
        {
            var typeChanged = !string.Equals(existing.TileType, normalizedType, StringComparison.Ordinal);
            existing.TileType = normalizedType;
            existing.MaxHealth = resolvedMaxHp;
            existing.Health = typeChanged && !health.HasValue ? resolvedMaxHp : resolvedHp;
            existing.UpdatedAt = updatedAt ?? DateTime.UtcNow;
            return existing.Clone();
        }

        var tile = new WorldTile
        {
            Id = id ?? Guid.NewGuid(),
            ZoneId = normalizedZone,
            TileX = tileX,
            TileY = tileY,
            Z = snappedZ,
            TileType = normalizedType,
            Health = resolvedHp,
            MaxHealth = resolvedMaxHp,
            UpdatedAt = updatedAt ?? DateTime.UtcNow
        };

        _tiles[key] = tile;

        var colKey = new ColumnKey(normalizedZone, tileX, tileY);
        if (!_columns.TryGetValue(colKey, out var colList))
        {
            colList = new List<WorldTile>();
            _columns[colKey] = colList;
        }
        colList.Add(tile);

        var chunkKey = new ZoneChunkKey(normalizedZone, ChunkCoord.FromPosition(tileX + 0.5f, tileY + 0.5f));
        if (!_chunkIndex.TryGetValue(chunkKey, out var set))
        {
            set = new HashSet<TileKey>();
            _chunkIndex[chunkKey] = set;
        }
        set.Add(key);
        IndexGlobalTile(key);

        return tile.Clone();
    }

    public WorldTile? GetTile(string zoneId, int tileX, int tileY, float z)
    {
        var normalizedZone = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        var key = new TileKey(normalizedZone, tileX, tileY, WorldTileTypes.ToZKey(z));
        return _tiles.TryGetValue(key, out var tile) ? tile.Clone() : null;
    }

    public bool RemoveTile(string zoneId, int tileX, int tileY, float z)
    {
        var normalizedZone = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        var key = new TileKey(normalizedZone, tileX, tileY, WorldTileTypes.ToZKey(z));
        return RemoveTileInternal(key);
    }

    private bool RemoveTileInternal(TileKey key)
    {
        if (!_tiles.Remove(key, out var removed))
        {
            return false;
        }

        var colKey = new ColumnKey(key.ZoneId, key.TileX, key.TileY);
        if (_columns.TryGetValue(colKey, out var colList))
        {
            colList.Remove(removed);
            if (colList.Count == 0)
            {
                _columns.Remove(colKey);
            }
        }

        var chunkKey = new ZoneChunkKey(key.ZoneId, ChunkCoord.FromPosition(key.TileX + 0.5f, key.TileY + 0.5f));
        if (_chunkIndex.TryGetValue(chunkKey, out var set))
        {
            set.Remove(key);
            if (set.Count == 0)
            {
                _chunkIndex.Remove(chunkKey);
            }
        }

        UnindexGlobalTile(key);
        return true;
    }

    public IReadOnlyList<WorldTileSnapshot> GetTilesInNeighborhood(string zoneId, ChunkCoord centerChunk, int chunkRadius = 1)
    {
        var results = new List<WorldTileSnapshot>();
        for (var dx = -chunkRadius; dx <= chunkRadius; dx++)
        {
            for (var dy = -chunkRadius; dy <= chunkRadius; dy++)
            {
                AppendChunkTiles(zoneId, new ChunkCoord(centerChunk.X + dx, centerChunk.Y + dy), results);
            }
        }

        return results;
    }

    /// <summary>
    /// Tiles that appear in <paramref name="newCenter"/>'s neighborhood but not <paramref name="oldCenter"/>'s.
    /// Used when walking so Wei does not restream the overlapping ~2/3 of the 3x3 every chunk step.
    /// </summary>
    public IReadOnlyList<WorldTileSnapshot> GetTilesInNeighborhoodDelta(
        string zoneId,
        ChunkCoord oldCenter,
        ChunkCoord newCenter,
        int chunkRadius = 1)
    {
        var oldChunks = new HashSet<(int X, int Y)>();
        for (var dx = -chunkRadius; dx <= chunkRadius; dx++)
        {
            for (var dy = -chunkRadius; dy <= chunkRadius; dy++)
            {
                oldChunks.Add((oldCenter.X + dx, oldCenter.Y + dy));
            }
        }

        var results = new List<WorldTileSnapshot>();
        for (var dx = -chunkRadius; dx <= chunkRadius; dx++)
        {
            for (var dy = -chunkRadius; dy <= chunkRadius; dy++)
            {
                var cx = newCenter.X + dx;
                var cy = newCenter.Y + dy;
                if (oldChunks.Contains((cx, cy)))
                {
                    continue;
                }

                AppendChunkTiles(zoneId, new ChunkCoord(cx, cy), results);
            }
        }

        return results;
    }

    private void AppendChunkTiles(string zoneId, ChunkCoord chunk, List<WorldTileSnapshot> results)
    {
        var ck = new ZoneChunkKey(zoneId, chunk);
        if (!_chunkIndex.TryGetValue(ck, out var keys))
        {
            return;
        }

        foreach (var key in keys)
        {
            if (_tiles.TryGetValue(key, out var tile))
            {
                results.Add(new WorldTileSnapshot(
                    tile.TileX,
                    tile.TileY,
                    tile.Z,
                    tile.TileType,
                    MathF.Round(tile.Health, 1),
                    MathF.Round(tile.MaxHealth, 1)));
            }
        }
    }

    /// <summary>
    /// Streams tiles in the global 3x3 neighborhood. Snapshot tileX/tileY are GLOBAL coords.
    /// </summary>
    public IReadOnlyList<WorldTileSnapshot> GetTilesInGlobalNeighborhood(ChunkCoord centerChunk, int chunkRadius = 1)
    {
        var results = new List<WorldTileSnapshot>();
        for (var dx = -chunkRadius; dx <= chunkRadius; dx++)
        {
            for (var dy = -chunkRadius; dy <= chunkRadius; dy++)
            {
                AppendGlobalChunkTiles(new ChunkCoord(centerChunk.X + dx, centerChunk.Y + dy), results);
            }
        }

        return results;
    }

    /// <summary>
    /// Newly visible global chunks when the viewer walks from <paramref name="oldCenter"/> to <paramref name="newCenter"/>.
    /// </summary>
    public IReadOnlyList<WorldTileSnapshot> GetTilesInGlobalNeighborhoodDelta(
        ChunkCoord oldCenter,
        ChunkCoord newCenter,
        int chunkRadius = 1)
    {
        var oldChunks = new HashSet<(int X, int Y)>();
        for (var dx = -chunkRadius; dx <= chunkRadius; dx++)
        {
            for (var dy = -chunkRadius; dy <= chunkRadius; dy++)
            {
                oldChunks.Add((oldCenter.X + dx, oldCenter.Y + dy));
            }
        }

        var results = new List<WorldTileSnapshot>();
        for (var dx = -chunkRadius; dx <= chunkRadius; dx++)
        {
            for (var dy = -chunkRadius; dy <= chunkRadius; dy++)
            {
                var cx = newCenter.X + dx;
                var cy = newCenter.Y + dy;
                if (oldChunks.Contains((cx, cy)))
                {
                    continue;
                }

                AppendGlobalChunkTiles(new ChunkCoord(cx, cy), results);
            }
        }

        return results;
    }

    private void AppendGlobalChunkTiles(ChunkCoord chunk, List<WorldTileSnapshot> results)
    {
        if (!_globalTileChunkIndex.TryGetValue(chunk, out var keys))
        {
            return;
        }

        foreach (var key in keys)
        {
            if (!_tiles.TryGetValue(key, out var tile))
            {
                continue;
            }

            if (_chunkWorld is null || !_chunkWorld.TryGetPlacement(tile.ZoneId, out var placement))
            {
                results.Add(new WorldTileSnapshot(
                    tile.TileX,
                    tile.TileY,
                    tile.Z,
                    tile.TileType,
                    MathF.Round(tile.Health, 1),
                    MathF.Round(tile.MaxHealth, 1)));
                continue;
            }

            results.Add(new WorldTileSnapshot(
                placement.ToGlobalTileX(tile.TileX),
                placement.ToGlobalTileY(tile.TileY),
                tile.Z,
                tile.TileType,
                MathF.Round(tile.Health, 1),
                MathF.Round(tile.MaxHealth, 1)));
        }
    }

    public IReadOnlyList<TerrainVertexSnapshot> GetTerrainVerticesInGlobalNeighborhood(
        ChunkCoord centerChunk,
        int chunkRadius = 1)
    {
        var results = new List<TerrainVertexSnapshot>();
        for (var dx = -chunkRadius; dx <= chunkRadius; dx++)
        {
            for (var dy = -chunkRadius; dy <= chunkRadius; dy++)
            {
                var chunk = new ChunkCoord(centerChunk.X + dx, centerChunk.Y + dy);
                if (!_globalTerrainChunkIndex.TryGetValue(chunk, out var keys))
                {
                    continue;
                }

                foreach (var key in keys)
                {
                    if (!_terrainVertices.TryGetValue(key, out var vertex))
                    {
                        continue;
                    }

                    if (_chunkWorld is null || !_chunkWorld.TryGetPlacement(vertex.ZoneId, out var placement))
                    {
                        results.Add(new TerrainVertexSnapshot(vertex.VertexX, vertex.VertexY, vertex.Z));
                        continue;
                    }

                    results.Add(new TerrainVertexSnapshot(
                        (int)MathF.Round(placement.ToGlobalX(vertex.VertexX)),
                        (int)MathF.Round(placement.ToGlobalY(vertex.VertexY)),
                        vertex.Z));
                }
            }
        }

        return results;
    }

    public void LoadTerrainVertices(IEnumerable<TerrainVertex> vertices)
    {
        _terrainVertices.Clear();
        _terrainChunkIndex.Clear();
        _globalTerrainChunkIndex.Clear();

        foreach (var v in vertices)
        {
            SetTerrainVertex(v.ZoneId, v.VertexX, v.VertexY, v.Z, v.Id, v.UpdatedAt);
        }
    }

    public TerrainVertex SetTerrainVertex(
        string zoneId,
        int vertexX,
        int vertexY,
        float z,
        Guid? id = null,
        DateTime? updatedAt = null)
    {
        var normalizedZone = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        var clampedZ = WorldTileTypes.SnapZ(Math.Clamp(z, TerrainHeightmap.MinSculptedZ, TerrainHeightmap.MaxSculptedZ));
        var key = new VertexKey(normalizedZone, vertexX, vertexY);

        if (_terrainVertices.TryGetValue(key, out var existing))
        {
            existing.Z = clampedZ;
            existing.UpdatedAt = updatedAt ?? DateTime.UtcNow;
            return existing.Clone();
        }

        var vertex = new TerrainVertex
        {
            Id = id ?? Guid.NewGuid(),
            ZoneId = normalizedZone,
            VertexX = vertexX,
            VertexY = vertexY,
            Z = clampedZ,
            UpdatedAt = updatedAt ?? DateTime.UtcNow
        };

        _terrainVertices[key] = vertex;

        var chunkKey = new ZoneChunkKey(normalizedZone, ChunkCoord.FromPosition(vertexX, vertexY));
        if (!_terrainChunkIndex.TryGetValue(chunkKey, out var set))
        {
            set = new HashSet<VertexKey>();
            _terrainChunkIndex[chunkKey] = set;
        }
        set.Add(key);
        IndexGlobalTerrain(key);

        return vertex.Clone();
    }

    public bool RemoveTerrainVertex(string zoneId, int vertexX, int vertexY)
    {
        var normalizedZone = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        var key = new VertexKey(normalizedZone, vertexX, vertexY);
        if (!_terrainVertices.Remove(key))
        {
            return false;
        }

        var chunkKey = new ZoneChunkKey(normalizedZone, ChunkCoord.FromPosition(vertexX, vertexY));
        if (_terrainChunkIndex.TryGetValue(chunkKey, out var set))
        {
            set.Remove(key);
            if (set.Count == 0)
            {
                _terrainChunkIndex.Remove(chunkKey);
            }
        }

        UnindexGlobalTerrain(key);
        return true;
    }

    public IReadOnlyList<TerrainVertexSnapshot> GetTerrainVerticesInNeighborhood(
        string zoneId,
        ChunkCoord centerChunk,
        int chunkRadius = 1)
    {
        var results = new List<TerrainVertexSnapshot>();
        for (var dx = -chunkRadius; dx <= chunkRadius; dx++)
        {
            for (var dy = -chunkRadius; dy <= chunkRadius; dy++)
            {
                var ck = new ZoneChunkKey(zoneId, new ChunkCoord(centerChunk.X + dx, centerChunk.Y + dy));
                if (!_terrainChunkIndex.TryGetValue(ck, out var keys))
                {
                    continue;
                }

                foreach (var key in keys)
                {
                    if (_terrainVertices.TryGetValue(key, out var vertex))
                    {
                        results.Add(new TerrainVertexSnapshot(vertex.VertexX, vertex.VertexY, vertex.Z));
                    }
                }
            }
        }

        return results;
    }

    /// <summary>
    /// Returns the authoritative ground elevation at integer terrain vertex (vx, vy):
    /// uses the admin-sculpted override when present, otherwise the deterministic rolling-hills heightmap.
    /// </summary>
    public float GetTerrainVertexZ(string zoneId, int vx, int vy)
    {
        var normalizedZone = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        if (_terrainVertices.TryGetValue(new VertexKey(normalizedZone, vx, vy), out var vertex))
        {
            return vertex.Z;
        }

        return TerrainHeightmap.EvaluateBaseZ(normalizedZone, vx, vy);
    }

    /// <summary>
    /// Evaluates the continuous bilinearly interpolated terrain height Z at any (worldX, worldY).
    /// Matches the client 2.5D rolling-hills mesh corner-for-corner.
    /// </summary>
    public float GetTerrainHeight(string zoneId, float worldX, float worldY)
    {
        var x0 = (int)MathF.Floor(worldX);
        var y0 = (int)MathF.Floor(worldY);
        var fx = Math.Clamp(worldX - x0, 0f, 1f);
        var fy = Math.Clamp(worldY - y0, 0f, 1f);

        var z00 = GetTerrainVertexZ(zoneId, x0, y0);
        var z10 = GetTerrainVertexZ(zoneId, x0 + 1, y0);
        var z01 = GetTerrainVertexZ(zoneId, x0, y0 + 1);
        var z11 = GetTerrainVertexZ(zoneId, x0 + 1, y0 + 1);

        var zTop = z00 + (z10 - z00) * fx;
        var zBot = z01 + (z11 - z01) * fx;
        return zTop + (zBot - zTop) * fy;
    }

    /// <summary>
    /// World Z used for natural-prop reach, hazards, and outdoor visibility — grounds legacy Z=0 hill flora.
    /// </summary>
    public float GetPropWorldZ(WorldTile tile)
    {
        var groundZ = GetTerrainHeight(tile.ZoneId, tile.TileX + 0.5f, tile.TileY + 0.5f);
        return WorldTileTypes.ResolveGroundedPropZ(tile.TileType, tile.Z, groundZ);
    }

    public float GetPropWorldZ(string zoneId, int tileX, int tileY, float storedZ, string tileType)
    {
        var groundZ = GetTerrainHeight(zoneId, tileX + 0.5f, tileY + 0.5f);
        return WorldTileTypes.ResolveGroundedPropZ(tileType, storedZ, groundZ);
    }

    /// <summary>
    /// Computes the local slope gradient magnitude across the current 1x1 terrain quad.
    /// Gentle rolling hills stay well below ~0.35; steep sculpted cliffs (> MaxWalkableSlope) block walking.
    /// </summary>
    public float GetTerrainSlopeMagnitude(string zoneId, float worldX, float worldY)
    {
        var x0 = (int)MathF.Floor(worldX);
        var y0 = (int)MathF.Floor(worldY);

        var z00 = GetTerrainVertexZ(zoneId, x0, y0);
        var z10 = GetTerrainVertexZ(zoneId, x0 + 1, y0);
        var z01 = GetTerrainVertexZ(zoneId, x0, y0 + 1);
        var z11 = GetTerrainVertexZ(zoneId, x0 + 1, y0 + 1);

        var dzdx = ((z10 - z00) + (z11 - z01)) * 0.5f;
        var dzdy = ((z01 - z00) + (z11 - z10)) * 0.5f;
        return MathF.Sqrt(dzdx * dzdx + dzdy * dzdy);
    }

    /// <summary>
    /// Applies a smooth admin terrain sculpting brush (Raise, Lower, Flatten, or Reset) around (centerX, centerY)
    /// and returns the modified/removed <see cref="TerrainVertex"/> records for SQL persistence.
    /// </summary>
    public (IReadOnlyList<TerrainVertex> Upserted, IReadOnlyList<(int X, int Y)> Removed) SculptTerrain(
        string zoneId,
        int centerX,
        int centerY,
        string mode,
        float targetZ)
    {
        var normalizedZone = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        var normalizedMode = TerrainSculptModes.Normalize(mode);
        var upserted = new List<TerrainVertex>();
        var removed = new List<(int X, int Y)>();

        (int Dx, int Dy)[] cross = [(0, 0), (-1, 0), (1, 0), (0, -1), (0, 1)];

        if (normalizedMode == TerrainSculptModes.Reset)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    var vx = centerX + dx;
                    var vy = centerY + dy;
                    if (RemoveTerrainVertex(normalizedZone, vx, vy))
                    {
                        removed.Add((vx, vy));
                    }
                }
            }
            return (upserted, removed);
        }

        if (normalizedMode == TerrainSculptModes.Flatten)
        {
            var flatZ = WorldTileTypes.SnapZ(Math.Clamp(targetZ, TerrainHeightmap.MinSculptedZ, TerrainHeightmap.MaxSculptedZ));
            // Flatten the full 3x3 vertex patch (4 completely level 1x1 tiles) so buildings sit 100% flush!
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    upserted.Add(SetTerrainVertex(normalizedZone, centerX + dx, centerY + dy, flatZ));
                }
            }
            return (upserted, removed);
        }

        // Raise / Lower: shift center vertex by ±0.25 and gently pull cardinal neighbors along
        // whenever the height gap exceeds 0.35 so hills stay organic and rolling instead of jagged spikes!
        var delta = normalizedMode == TerrainSculptModes.Raise ? 0.25f : -0.25f;
        var currentCenter = GetTerrainVertexZ(normalizedZone, centerX, centerY);
        var newCenterZ = WorldTileTypes.SnapZ(
            Math.Clamp(currentCenter + delta, TerrainHeightmap.MinSculptedZ, TerrainHeightmap.MaxSculptedZ));
        upserted.Add(SetTerrainVertex(normalizedZone, centerX, centerY, newCenterZ));

        for (var i = 1; i < cross.Length; i++)
        {
            var vx = centerX + cross[i].Dx;
            var vy = centerY + cross[i].Dy;
            var neighborZ = GetTerrainVertexZ(normalizedZone, vx, vy);
            if (delta > 0f && newCenterZ - neighborZ > 0.35f)
            {
                var lifted = WorldTileTypes.SnapZ(MathF.Min(newCenterZ - 0.25f, neighborZ + 0.25f));
                upserted.Add(SetTerrainVertex(normalizedZone, vx, vy, lifted));
            }
            else if (delta < 0f && neighborZ - newCenterZ > 0.35f)
            {
                var lowered = WorldTileTypes.SnapZ(MathF.Max(newCenterZ + 0.25f, neighborZ - 0.25f));
                upserted.Add(SetTerrainVertex(normalizedZone, vx, vy, lowered));
            }
        }

        return (upserted, removed);
    }

    /// <summary>
    /// Resolves player movement from (currentX, currentY, currentZ) toward (targetX, targetY) with
    /// separate X/Y sliding against solid walls/railings, drop-off protection, and continuous Z ramp climbing.
    /// </summary>
    public (float X, float Y, float Z) ResolveMovement(
        string zoneId,
        float currentX,
        float currentY,
        float currentZ,
        float targetX,
        float targetY)
    {
        float x = currentX;
        float y = currentY;
        float z = currentZ;

        // Resolve X axis first so diagonal movement slides smoothly along North/South walls.
        if (MathF.Abs(targetX - x) > 0.00001f &&
            CanStandAt(zoneId, targetX, y, z, out var nextZAfterX))
        {
            x = targetX;
            z = nextZAfterX;
        }

        // Resolve Y axis second so diagonal movement slides smoothly along East/West walls.
        if (MathF.Abs(targetY - y) > 0.00001f &&
            CanStandAt(zoneId, x, targetY, z, out var nextZAfterY))
        {
            y = targetY;
            z = nextZAfterY;
        }

        return (x, y, MathF.Round(z, 3));
    }

    /// <summary>
    /// Terrain height at global XY: resolve zone membership, convert to local, sample zone heightfield.
    /// </summary>
    public float GetTerrainHeightGlobal(float globalX, float globalY)
    {
        var zoneId = ResolveZoneForGlobal(globalX, globalY);
        if (zoneId is null || _chunkWorld is null || !_chunkWorld.TryGetPlacement(zoneId, out var placement))
        {
            return TerrainHeightmap.EvaluateBaseZ("StartingValley_Center", globalX, globalY);
        }

        return GetTerrainHeight(zoneId, placement.ToLocalX(globalX), placement.ToLocalY(globalY));
    }

    public bool TryFindSupportZGlobal(float globalX, float globalY, float currentZ, out float bestZ)
    {
        bestZ = currentZ;
        if (_chunkWorld is null)
        {
            return false;
        }

        // Tip lines are owned by Floor for membership, but abutting zones still contribute
        // walkable floors/terrain at the shared global edge (Wei road ends where Floor begins).
        var found = false;
        var bestScore = float.MaxValue;
        foreach (var placement in _chunkWorld.Placements)
        {
            if (!placement.ContainsGlobal(globalX, globalY))
            {
                continue;
            }

            if (!TryFindSupportZ(
                    placement.ZoneId,
                    placement.ToLocalX(globalX),
                    placement.ToLocalY(globalY),
                    currentZ,
                    out var candidateZ))
            {
                continue;
            }

            var score = MathF.Abs(candidateZ - currentZ);
            if (score < bestScore)
            {
                bestScore = score;
                bestZ = candidateZ;
                found = true;
            }
        }

        return found;
    }

    /// <summary>
    /// Resolves movement in global XY with per-probe zone membership (silent edge crossing).
    /// </summary>
    public (float X, float Y, float Z) ResolveMovementGlobal(
        float currentX,
        float currentY,
        float currentZ,
        float targetX,
        float targetY)
    {
        float x = currentX;
        float y = currentY;
        float z = currentZ;

        if (MathF.Abs(targetX - x) > 0.00001f &&
            CanStandAtGlobal(targetX, y, z, out var nextZAfterX))
        {
            x = targetX;
            z = nextZAfterX;
        }

        if (MathF.Abs(targetY - y) > 0.00001f &&
            CanStandAtGlobal(x, targetY, z, out var nextZAfterY))
        {
            y = targetY;
            z = nextZAfterY;
        }

        return (x, y, MathF.Round(z, 3));
    }

    public bool CanStandAtGlobal(float globalX, float globalY, float currentZ, out float surfaceZ)
    {
        if (!TryFindSupportZGlobal(globalX, globalY, currentZ, out surfaceZ))
        {
            return false;
        }

        if (_chunkWorld is null)
        {
            return false;
        }

        foreach (var placement in _chunkWorld.Placements)
        {
            if (!placement.ContainsGlobal(globalX, globalY))
            {
                continue;
            }

            if (IsBlockedByWallAt(
                    placement.ZoneId,
                    placement.ToLocalX(globalX),
                    placement.ToLocalY(globalY),
                    surfaceZ))
            {
                return false;
            }
        }

        return true;
    }

    private string? ResolveZoneForGlobal(float globalX, float globalY)
    {
        if (_chunkWorld is not null)
        {
            var resolved = _chunkWorld.ResolveZone(globalX, globalY);
            if (resolved is not null)
            {
                return resolved;
            }
        }

        return null;
    }

    /// <summary>
    /// Bakes abutting edge heights: average both sides and write a sculpt strip ±1.
    /// Returns sculpted vertices for optional SQL persistence (admin bake).
    /// </summary>
    public void BakeClanEdgeHeights() => BakeClanEdgeHeightsCollecting();

    /// <summary>
    /// Same as <see cref="BakeClanEdgeHeights"/> but returns every sculpted/regrounded vertex for SQL upsert.
    /// </summary>
    public IReadOnlyList<TerrainVertex> BakeClanEdgeHeightsCollecting(string? edgeLabel = null)
    {
        var collected = new List<TerrainVertex>();
        if (_chunkWorld is null)
        {
            return collected;
        }

        foreach (var link in _chunkWorld.EdgeLinks)
        {
            if (!string.IsNullOrWhiteSpace(edgeLabel) &&
                !string.Equals(link.Label, edgeLabel.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            BakeEdgeLink(link, collected);
        }

        return collected;
    }

    /// <summary>
    /// Samples |Δh| along edge vertices for admin Δh heatmap preview (does not mutate terrain).
    /// </summary>
    public IReadOnlyList<EdgeHeightSample> SampleEdgeHeightDeltas(string? edgeLabel = null)
    {
        var samples = new List<EdgeHeightSample>();
        if (_chunkWorld is null)
        {
            return samples;
        }

        foreach (var link in _chunkWorld.EdgeLinks)
        {
            if (!string.IsNullOrWhiteSpace(edgeLabel) &&
                !string.Equals(link.Label, edgeLabel.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!_chunkWorld.TryGetPlacement(link.ZoneA, out var placeA) ||
                !_chunkWorld.TryGetPlacement(link.ZoneB, out var placeB))
            {
                continue;
            }

            if (link.IsHorizontal)
            {
                var gy = link.MinGY;
                for (var gx = (int)MathF.Floor(link.MinGX); gx <= (int)MathF.Ceiling(link.MaxGX); gx++)
                {
                    var delta = EdgeHeightDeltaAt(placeA, placeB, gx, gy);
                    samples.Add(new EdgeHeightSample(link.Label, gx, gy, delta));
                }
            }
            else
            {
                var gx = link.MinGX;
                for (var gy = (int)MathF.Floor(link.MinGY); gy <= (int)MathF.Ceiling(link.MaxGY); gy++)
                {
                    var delta = EdgeHeightDeltaAt(placeA, placeB, gx, gy);
                    samples.Add(new EdgeHeightSample(link.Label, gx, gy, delta));
                }
            }
        }

        return samples;
    }

    private void BakeEdgeLink(EdgeLink link, List<TerrainVertex>? collected = null)
    {
        if (_chunkWorld is null ||
            !_chunkWorld.TryGetPlacement(link.ZoneA, out var placeA) ||
            !_chunkWorld.TryGetPlacement(link.ZoneB, out var placeB))
        {
            return;
        }

        if (link.IsHorizontal)
        {
            var gy = link.MinGY;
            for (var gx = (int)MathF.Floor(link.MinGX); gx <= (int)MathF.Ceiling(link.MaxGX); gx++)
            {
                for (var strip = -1; strip <= 1; strip++)
                {
                    BakeEdgeVertex(placeA, placeB, gx, gy + strip, collected);
                }
            }

            // Midpoint of the abutment — smooth inland approaches so MaxStepHeight is respected.
            var midX = link.MidGX;
            SmoothCorridorApproach(placeA, midX, gy, collected);
            SmoothCorridorApproach(placeB, midX, gy, collected);
        }
        else
        {
            var gx = link.MinGX;
            for (var gy = (int)MathF.Floor(link.MinGY); gy <= (int)MathF.Ceiling(link.MaxGY); gy++)
            {
                for (var strip = -1; strip <= 1; strip++)
                {
                    BakeEdgeVertex(placeA, placeB, gx + strip, gy, collected);
                }
            }

            var midY = link.MidGY;
            SmoothCorridorApproach(placeA, gx, midY, collected);
            SmoothCorridorApproach(placeB, gx, midY, collected);
        }
    }

    /// <summary>
    /// Walks inland from a global tip along the corridor and pulls floor/terrain Z toward the tip
    /// in MaxStepHeight increments so baked seams are actually walkable.
    /// </summary>
    private void SmoothCorridorApproach(
        ZonePlacement placement,
        float globalX,
        float globalY,
        List<TerrainVertex>? collected = null)
    {
        var tipLocalX = (int)MathF.Round(placement.ToLocalX(globalX));
        var tipLocalY = (int)MathF.Round(placement.ToLocalY(globalY));
        var tipZ = GetTerrainVertexZ(placement.ZoneId, tipLocalX, tipLocalY);

        // Inland is toward zone origin in local space.
        var dirX = Math.Sign(0 - tipLocalX);
        var dirY = Math.Sign(0 - tipLocalY);
        if (dirX == 0 && dirY == 0)
        {
            return;
        }

        var z = tipZ;
        for (var step = 1; step <= 10; step++)
        {
            var tx = tipLocalX + dirX * step;
            var ty = tipLocalY + dirY * step;
            if (!placement.ContainsLocal(tx, ty))
            {
                break;
            }

            var floorZ = FindExactFloorZ(placement.ZoneId, tx, ty);
            var terrainZ = GetTerrainVertexZ(placement.ZoneId, tx, ty);
            var current = floorZ ?? terrainZ;
            float nextZ;
            if (MathF.Abs(current - z) <= MaxStepHeight)
            {
                nextZ = current;
            }
            else
            {
                nextZ = WorldTileTypes.SnapZ(z + MathF.Sign(current - z) * MaxStepHeight);
            }

            CollectTerrainVertex(SetTerrainVertex(placement.ZoneId, tx, ty, nextZ), collected);
            RegroundEdgeFloorTiles(placement.ZoneId, tx, ty, nextZ);
            z = nextZ;
        }
    }

    private float? FindExactFloorZ(string zoneId, int tileX, int tileY)
    {
        if (!_columns.TryGetValue(new ColumnKey(zoneId, tileX, tileY), out var tiles))
        {
            return null;
        }

        float? best = null;
        foreach (var tile in tiles)
        {
            if (!WorldTileTypes.IsFloor(tile.TileType))
            {
                continue;
            }

            best = best is null ? tile.Z : MathF.Min(best.Value, tile.Z);
        }

        return best;
    }

    private void BakeEdgeVertex(
        ZonePlacement placeA,
        ZonePlacement placeB,
        float gx,
        float gy,
        List<TerrainVertex>? collected = null)
    {
        var lxA = placeA.ToLocalX(gx);
        var lyA = placeA.ToLocalY(gy);
        var lxB = placeB.ToLocalX(gx);
        var lyB = placeB.ToLocalY(gy);

        // Only sculpt when the global point maps onto both local AABBs (or within a 1-tile halo).
        if (!placeA.ContainsLocal(lxA, lyA) &&
            !placeA.ContainsLocal(lxA, lyA + 0.01f) &&
            !placeA.ContainsLocal(lxA, lyA - 0.01f))
        {
            if (MathF.Abs(lxA) > placeA.LocalReach + 1.5f ||
                MathF.Abs(lyA) > placeA.LocalReach + 1.5f)
            {
                return;
            }
        }

        var vxA = (int)MathF.Round(lxA);
        var vyA = (int)MathF.Round(lyA);
        var vxB = (int)MathF.Round(lxB);
        var vyB = (int)MathF.Round(lyB);

        var hA = GetTerrainVertexZ(placeA.ZoneId, vxA, vyA);
        var hB = GetTerrainVertexZ(placeB.ZoneId, vxB, vyB);
        var avg = WorldTileTypes.SnapZ(0.5f * (hA + hB));
        // Corridor tips often sit on Z≈0 pads in one zone and raised ground-floors in the other.
        // Prefer the lower existing floor Z (usually 0) so walkers never face a >MaxStepHeight cliff.
        var floorA = FindEdgeFloorZ(placeA.ZoneId, vxA, vyA);
        var floorB = FindEdgeFloorZ(placeB.ZoneId, vxB, vyB);
        float target;
        if (floorA is not null || floorB is not null)
        {
            // Clan corridor tips are roads — flatten the seam to Z=0 so both approaches
            // stay within MaxStepHeight after SmoothCorridorApproach.
            target = 0f;
        }
        else
        {
            target = avg;
        }

        CollectTerrainVertex(SetTerrainVertex(placeA.ZoneId, vxA, vyA, target), collected);
        CollectTerrainVertex(SetTerrainVertex(placeB.ZoneId, vxB, vyB, target), collected);
        RegroundEdgeFloorTiles(placeA.ZoneId, vxA, vyA, target);
        RegroundEdgeFloorTiles(placeB.ZoneId, vxB, vyB, target);
    }

    private static void CollectTerrainVertex(TerrainVertex vertex, List<TerrainVertex>? collected)
    {
        if (collected is null)
        {
            return;
        }

        for (var i = 0; i < collected.Count; i++)
        {
            if (collected[i].Id == vertex.Id ||
                (string.Equals(collected[i].ZoneId, vertex.ZoneId, StringComparison.OrdinalIgnoreCase) &&
                 collected[i].VertexX == vertex.VertexX &&
                 collected[i].VertexY == vertex.VertexY))
            {
                collected[i] = vertex;
                return;
            }
        }

        collected.Add(vertex);
    }

    private float? FindEdgeFloorZ(string zoneId, int tileX, int tileY)
    {
        float? best = null;
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                if (!_columns.TryGetValue(new ColumnKey(zoneId, tileX + dx, tileY + dy), out var tiles))
                {
                    continue;
                }

                foreach (var tile in tiles)
                {
                    if (!WorldTileTypes.IsFloor(tile.TileType))
                    {
                        continue;
                    }

                    best = best is null ? tile.Z : MathF.Min(best.Value, tile.Z);
                }
            }
        }

        return best;
    }

    /// <summary>
    /// Corridor StoneFloor tiles authored to per-zone base height must match the baked seam Z
    /// so walkers on Z≈0 Wei roads can step onto Floor tip pads.
    /// </summary>
    private void RegroundEdgeFloorTiles(string zoneId, int tileX, int tileY, float groundZ)
    {
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                var tx = tileX + dx;
                var ty = tileY + dy;
                var colKey = new ColumnKey(zoneId, tx, ty);
                if (!_columns.TryGetValue(colKey, out var tiles))
                {
                    continue;
                }

                foreach (var tile in tiles.ToArray())
                {
                    if (!WorldTileTypes.IsFloor(tile.TileType))
                    {
                        continue;
                    }

                    if (MathF.Abs(tile.Z - groundZ) <= 0.01f)
                    {
                        continue;
                    }

                    var prevZ = tile.Z;
                    var tileType = tile.TileType;
                    var id = tile.Id;
                    var hp = tile.Health;
                    var maxHp = tile.MaxHealth;
                    RemoveTile(zoneId, tx, ty, prevZ);
                    SetTile(zoneId, tx, ty, groundZ, tileType, id, DateTime.UtcNow, hp, maxHp);
                }
            }
        }
    }

    /// <summary>
    /// Max |Δh| along clan-triangle edge vertices after bake (should be ≤ MaxStepHeight/2).
    /// </summary>
    public float MaxClanEdgeHeightDelta()
    {
        if (_chunkWorld is null)
        {
            return 0f;
        }

        var maxDelta = 0f;
        foreach (var link in _chunkWorld.EdgeLinks)
        {
            if (!_chunkWorld.TryGetPlacement(link.ZoneA, out var placeA) ||
                !_chunkWorld.TryGetPlacement(link.ZoneB, out var placeB))
            {
                continue;
            }

            if (link.IsHorizontal)
            {
                var gy = link.MinGY;
                for (var gx = (int)MathF.Floor(link.MinGX); gx <= (int)MathF.Ceiling(link.MaxGX); gx++)
                {
                    maxDelta = MathF.Max(maxDelta, EdgeHeightDeltaAt(placeA, placeB, gx, gy));
                }
            }
            else
            {
                var gx = link.MinGX;
                for (var gy = (int)MathF.Floor(link.MinGY); gy <= (int)MathF.Ceiling(link.MaxGY); gy++)
                {
                    maxDelta = MathF.Max(maxDelta, EdgeHeightDeltaAt(placeA, placeB, gx, gy));
                }
            }
        }

        return maxDelta;
    }

    private float EdgeHeightDeltaAt(ZonePlacement placeA, ZonePlacement placeB, float gx, float gy)
    {
        var vxA = (int)MathF.Round(placeA.ToLocalX(gx));
        var vyA = (int)MathF.Round(placeA.ToLocalY(gy));
        var vxB = (int)MathF.Round(placeB.ToLocalX(gx));
        var vyB = (int)MathF.Round(placeB.ToLocalY(gy));
        return MathF.Abs(
            GetTerrainVertexZ(placeA.ZoneId, vxA, vyA) -
            GetTerrainVertexZ(placeB.ZoneId, vxB, vyB));
    }

    /// <summary>
    /// Checks whether a player currently at <paramref name="currentZ"/> can validly stand at (worldX, worldY),
    /// returning the continuous target surface height <paramref name="surfaceZ"/> (including stair ramps).
    /// </summary>
    public bool CanStandAt(string zoneId, float worldX, float worldY, float currentZ, out float surfaceZ)
    {
        if (!TryFindSupportZ(zoneId, worldX, worldY, currentZ, out surfaceZ))
        {
            return false;
        }

        return !IsBlockedByWallAt(zoneId, worldX, worldY, surfaceZ);
    }

    /// <summary>
    /// Clips a Striker beam ray at elevation <paramref name="casterZ"/> against solid walls (StoneWall/WoodWall),
    /// while allowing beams to fly freely over Railings and lower/higher walls on other elevations.
    /// </summary>
    public float ClipRayToWalls(
        string zoneId,
        float originX,
        float originY,
        float casterZ,
        float dirX,
        float dirY,
        float maxRange)
    {
        const float step = 0.20f;
        for (var dist = step; dist <= maxRange; dist += step)
        {
            var px = originX + dirX * dist;
            var py = originY + dirY * dist;
            var tx = (int)MathF.Floor(px);
            var ty = (int)MathF.Floor(py);

            if (_columns.TryGetValue(new ColumnKey(zoneId, tx, ty), out var tiles))
            {
                foreach (var tile in tiles)
                {
                    if (!WorldTileTypes.BlocksProjectiles(tile.TileType))
                    {
                        continue;
                    }

                    // Projectile travels around waist height (~casterZ + 0.35), blocked by walls overlapping that band.
                    var rayZ = casterZ + 0.35f;
                    if (rayZ >= tile.Z && rayZ <= tile.Z + WorldTileTypes.WallHeight)
                    {
                        return MathF.Max(0.4f, dist);
                    }
                }
            }

            // Rising hills also naturally block horizontal Striker beams!
            if (GetTerrainHeight(zoneId, px, py) > casterZ + 0.55f)
            {
                return MathF.Max(0.4f, dist);
            }
        }

        return maxRange;
    }

    /// <summary>
    /// Traces a horizontal skill ray at <paramref name="casterZ"/> and returns the clipped range,
    /// first hit solid wall tile (if any), and whether the ray struck rising terrain.
    /// </summary>
    public (float Range, WorldTile? HitTile, bool HitTerrain, float ImpactX, float ImpactY) TraceRayImpact(
        string zoneId,
        float originX,
        float originY,
        float casterZ,
        float dirX,
        float dirY,
        float maxRange)
    {
        const float step = 0.20f;
        for (var dist = step; dist <= maxRange; dist += step)
        {
            var px = originX + dirX * dist;
            var py = originY + dirY * dist;
            var tx = (int)MathF.Floor(px);
            var ty = (int)MathF.Floor(py);

            if (_columns.TryGetValue(new ColumnKey(zoneId, tx, ty), out var tiles))
            {
                foreach (var tile in tiles)
                {
                    if (!WorldTileTypes.BlocksProjectiles(tile.TileType))
                    {
                        continue;
                    }

                    var rayZ = casterZ + 0.35f;
                    if (rayZ >= tile.Z && rayZ <= tile.Z + WorldTileTypes.WallHeight)
                    {
                        return (MathF.Max(0.4f, dist), tile.Clone(), false, px, py);
                    }
                }
            }

            if (GetTerrainHeight(zoneId, px, py) > casterZ + 0.55f)
            {
                return (MathF.Max(0.4f, dist), null, true, px, py);
            }
        }

        return (maxRange, null, false, originX + dirX * maxRange, originY + dirY * maxRange);
    }

    /// <summary>
    /// Returns all placed tiles within <paramref name="radius"/> horizontally and <paramref name="zTolerance"/> vertically.
    /// </summary>
    public IReadOnlyList<WorldTile> GetTilesInRadius(
        string zoneId,
        float centerX,
        float centerY,
        float centerZ,
        float radius,
        float zTolerance = 0.85f)
    {
        var results = new List<WorldTile>();
        var minTx = (int)MathF.Floor(centerX - radius);
        var maxTx = (int)MathF.Floor(centerX + radius);
        var minTy = (int)MathF.Floor(centerY - radius);
        var maxTy = (int)MathF.Floor(centerY + radius);
        var radiusSq = radius * radius;

        for (var tx = minTx; tx <= maxTx; tx++)
        {
            for (var ty = minTy; ty <= maxTy; ty++)
            {
                var dx = (tx + 0.5f) - centerX;
                var dy = (ty + 0.5f) - centerY;
                if (dx * dx + dy * dy > radiusSq)
                {
                    continue;
                }

                if (_columns.TryGetValue(new ColumnKey(zoneId, tx, ty), out var tiles))
                {
                    foreach (var tile in tiles)
                    {
                        var tileWorldZ = GetPropWorldZ(tile);
                        if (MathF.Abs(tileWorldZ - centerZ) <= zTolerance)
                        {
                            results.Add(tile.Clone());
                        }
                    }
                }
            }
        }

        return results;
    }

    /// <summary>
    /// Applies structural damage to a placed tile. Removes the tile if its Health reaches 0.
    /// </summary>
    public bool DamageTile(
        string zoneId,
        int tileX,
        int tileY,
        float z,
        float damage,
        out WorldTile? affectedTile,
        out bool destroyed)
    {
        var normalizedZone = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        var key = new TileKey(normalizedZone, tileX, tileY, WorldTileTypes.ToZKey(z));

        if (!_tiles.TryGetValue(key, out var tile) || damage <= 0f)
        {
            affectedTile = null;
            destroyed = false;
            return false;
        }

        tile.Health = MathF.Max(0f, MathF.Round(tile.Health - damage, 1));
        tile.UpdatedAt = DateTime.UtcNow;

        if (tile.Health <= 0.01f)
        {
            affectedTile = tile.Clone();
            RemoveTileInternal(key);
            destroyed = true;
            return true;
        }

        affectedTile = tile.Clone();
        destroyed = false;
        return true;
    }

    /// <summary>
    /// Restores durability on a placed structure. Returns false when the tile is missing or already sound.
    /// </summary>
    public bool TryRestoreTileHealth(
        string zoneId,
        int tileX,
        int tileY,
        float z,
        float amount,
        out WorldTile? updated)
    {
        var normalizedZone = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        var key = new TileKey(normalizedZone, tileX, tileY, WorldTileTypes.ToZKey(z));
        if (!_tiles.TryGetValue(key, out var tile) || amount <= 0f || tile.Health >= tile.MaxHealth - 0.05f)
        {
            updated = _tiles.TryGetValue(key, out tile) ? tile.Clone() : null;
            return false;
        }

        tile.Health = MathF.Min(tile.MaxHealth, MathF.Round(tile.Health + amount, 1));
        tile.UpdatedAt = DateTime.UtcNow;
        updated = tile.Clone();
        return true;
    }

    /// <summary>Living flora tiles (trees, herbs, thornvines, …) for growth / hazard pulses.</summary>
    public IReadOnlyList<WorldTile> SnapshotLivingFlora()
    {
        var list = new List<WorldTile>();
        foreach (var tile in _tiles.Values)
        {
            if (WorldTileTypes.IsLivingFlora(tile.TileType))
            {
                list.Add(tile.Clone());
            }
        }

        return list;
    }

    /// <summary>
    /// Promotes a mature sapling (full HP) into its adult form. Returns false when not eligible.
    /// </summary>
    public bool TryPromoteFlora(
        string zoneId,
        int tileX,
        int tileY,
        float z,
        out WorldTile? promoted)
    {
        var normalizedZone = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        var key = new TileKey(normalizedZone, tileX, tileY, WorldTileTypes.ToZKey(z));
        if (!_tiles.TryGetValue(key, out var tile))
        {
            promoted = null;
            return false;
        }

        var mature = FloraCatalog.MatureForm(tile.TileType);
        if (mature is null || tile.Health < tile.MaxHealth - 0.05f)
        {
            promoted = tile.Clone();
            return false;
        }

        promoted = SetTile(
            tile.ZoneId,
            tile.TileX,
            tile.TileY,
            tile.Z,
            mature,
            tile.Id,
            DateTime.UtcNow);
        return promoted is not null;
    }

    /// <summary>
    /// Applies damage to a terrain ground vertex (e.g., Earth/Force shockwaves).
    /// When the vertex's durability reaches 0, it craters downward by -0.25 Z (persisted to TerrainVertices)
    /// and resets durability for the next layer of earth.
    /// </summary>
    public (float RemainingDurability, TerrainVertex? CrateredVertex, bool Cratered) DamageTerrainVertex(
        string zoneId,
        int vertexX,
        int vertexY,
        float damage)
    {
        var normalizedZone = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        var key = new VertexKey(normalizedZone, vertexX, vertexY);
        var currentHp = _terrainDurability.TryGetValue(key, out var hp) ? hp : _groundHealth;
        var nextHp = currentHp - MathF.Max(0f, damage);

        if (nextHp <= 0.01f)
        {
            var currentZ = GetTerrainVertexZ(normalizedZone, vertexX, vertexY);
            var targetZ = MathF.Max(TerrainHeightmap.MinSculptedZ, currentZ - 0.25f);
            if (targetZ < currentZ - 0.01f)
            {
                var cratered = SetTerrainVertex(normalizedZone, vertexX, vertexY, targetZ);
                _terrainDurability[key] = _groundHealth;
                return (_groundHealth, cratered, true);
            }

            _terrainDurability[key] = _groundHealth;
            return (_groundHealth, null, false);
        }

        _terrainDurability[key] = MathF.Round(nextHp, 1);
        return (_terrainDurability[key], null, false);
    }

    /// <summary>
    /// Finds the best reachable walkable surface height at (worldX, worldY) within <see cref="MaxStepHeight"/>
    /// of <paramref name="currentZ"/>. Prefers stair ramps cleanly over flat ground at stairwell openings.
    /// </summary>
    public bool TryFindSupportZ(string zoneId, float worldX, float worldY, float currentZ, out float bestZ)
    {
        var tx = (int)MathF.Floor(worldX);
        var ty = (int)MathF.Floor(worldY);
        var colKey = new ColumnKey(zoneId, tx, ty);
        var terrainZ = GetTerrainHeight(zoneId, worldX, worldY);

        bool found = false;
        bool foundStair = false;
        float chosenZ = currentZ;
        float bestScore = float.MaxValue;
        bool hasStairCoveringGround = false;

        if (_columns.TryGetValue(colKey, out var colTiles))
        {
            foreach (var tile in colTiles)
            {
                if (WorldTileTypes.IsStairs(tile.TileType))
                {
                    if (tile.Z <= terrainZ + 0.05f && tile.Z + WorldTileTypes.StairRise >= terrainZ - 0.05f)
                    {
                        hasStairCoveringGround = true;
                    }

                    var rampZ = WorldTileTypes.EvaluateStairHeight(tile.TileType, tx, ty, tile.Z, worldX, worldY);
                    var diff = MathF.Abs(rampZ - currentZ);
                    if (diff <= MaxStepHeight)
                    {
                        // Active reachable stair ramps always take priority over flat ground on the same tile.
                        var score = diff - 0.25f;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            chosenZ = rampZ;
                            found = true;
                            foundStair = true;
                        }
                    }
                }
                else if (WorldTileTypes.IsFloor(tile.TileType))
                {
                    var diff = MathF.Abs(tile.Z - currentZ);
                    if (diff <= MaxStepHeight)
                    {
                        var score = diff - 0.02f;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            chosenZ = tile.Z;
                            found = true;
                        }
                    }
                }
            }
        }

        // Continuous open rolling-hills terrain surface (replaced whenever a stair ramp bridges it on this tile).
        if (!hasStairCoveringGround && !foundStair)
        {
            var groundDiff = MathF.Abs(terrainZ - currentZ);
            var slope = GetTerrainSlopeMagnitude(zoneId, worldX, worldY);
            if (groundDiff <= MaxStepHeight && slope <= MaxWalkableSlope && groundDiff < bestScore)
            {
                chosenZ = terrainZ;
                found = true;
            }
        }

        bestZ = chosenZ;
        return found;
    }

    private bool IsBlockedByWallAt(string zoneId, float worldX, float worldY, float standingZ)
    {
        var minTx = (int)MathF.Floor(worldX - PlayerRadius);
        var maxTx = (int)MathF.Floor(worldX + PlayerRadius);
        var minTy = (int)MathF.Floor(worldY - PlayerRadius);
        var maxTy = (int)MathF.Floor(worldY + PlayerRadius);

        for (var tx = minTx; tx <= maxTx; tx++)
        {
            for (var ty = minTy; ty <= maxTy; ty++)
            {
                if (!_columns.TryGetValue(new ColumnKey(zoneId, tx, ty), out var tiles))
                {
                    continue;
                }

                // Circle vs tile AABB [tx, tx+1] x [ty, ty+1] intersection test
                var closestX = Math.Clamp(worldX, tx, tx + 1f);
                var closestY = Math.Clamp(worldY, ty, ty + 1f);
                var dx = worldX - closestX;
                var dy = worldY - closestY;
                if (dx * dx + dy * dy >= PlayerRadius * PlayerRadius)
                {
                    continue;
                }

                foreach (var tile in tiles)
                {
                    if (!WorldTileTypes.BlocksMovement(tile.TileType))
                    {
                        continue;
                    }

                    var blockerHeight = tile.TileType == WorldTileTypes.Railing
                        ? WorldTileTypes.RailingHeight
                        : WorldTileTypes.WallHeight;

                    // Natural props use grounded world Z (legacy Z=0 basin/hill flora); walls use stored Z.
                    var blockerZ = WorldTileTypes.IsNaturalProp(tile.TileType)
                        ? GetPropWorldZ(tile)
                        : tile.Z;

                    // Block when player's elevation overlaps this wall/railing's vertical span [blockerZ, blockerZ + height).
                    if (standingZ >= blockerZ - 0.18f && standingZ < blockerZ + blockerHeight - 0.12f)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Builds the starter multi-elevation landmark set for StartingValley_Center:
    /// - Sacred Valley Pavilion (Z = 0.0 stone hall, Z = 1.0 overhanging wood balcony with railings, Z = 2.0 watchtower)
    /// - Subterranean Spirit Cellar (Z = -1.0 carved stone chamber reached by smooth descending stairs)
    /// - Raised Meditation Plinth west of spawn (Z = 0.25 &amp; Z = 0.50 step-up stone terrace)
    /// Spawn (0, 0, 0) remains completely open.
    /// </summary>
    public static IReadOnlyList<WorldTile> BuildStarterValleyTiles(string zoneId = "StartingValley_Center")
    {
        var list = new List<WorldTile>();
        var now = DateTime.UtcNow;

        void Add(int x, int y, float z, string type)
        {
            var maxHp = WorldTileTypes.GetDefaultMaxHealth(type);
            list.Add(new WorldTile
            {
                Id = Guid.NewGuid(),
                ZoneId = zoneId,
                TileX = x,
                TileY = y,
                Z = WorldTileTypes.SnapZ(z),
                TileType = type,
                Health = maxHp,
                MaxHealth = maxHp,
                UpdatedAt = now
            });
        }

        // 1. GROUND LEVEL (Z = 0.0): Sacred Pavilion Hall (X: 3..11, Y: -9..-2)
        for (var x = 3; x <= 11; x++)
        {
            for (var y = -9; y <= -2; y++)
            {
                // Leave stairwell openings un-floored at Z=0 so stair ramps take over cleanly
                if ((x == 10 && y == -5) || (x == 5 && y == -7))
                {
                    continue;
                }

                var isNorth = y == -9;
                var isSouth = y == -2;
                var isWest = x == 3;
                var isEast = x == 11;

                // Open wide south entrance (X: 6..8, Y: -2) and west archway (X: 3, Y: -5..-4)
                var isSouthDoor = isSouth && x is >= 6 and <= 8;
                var isWestDoor = isWest && y is -5 or -4;

                if ((isNorth || isSouth || isWest || isEast) && !isSouthDoor && !isWestDoor)
                {
                    Add(x, y, 0.0f, WorldTileTypes.StoneWall);
                }
                else
                {
                    Add(x, y, 0.0f, WorldTileTypes.StoneFloor);
                }
            }
        }

        // Welcome courtyard stepping stones outside the south entrance (Z = 0.0)
        for (var x = 6; x <= 8; x++)
        {
            Add(x, -1, 0.0f, WorldTileTypes.StoneFloor);
            Add(x, 0, 0.0f, WorldTileTypes.StoneFloor);
        }

        // Smooth Staircase UP from Z = 0.0 -> Z = 1.0 (walk North from (10, -4) across (10, -5) onto (10, -6, Z=1.0))
        Add(10, -5, 0.0f, WorldTileTypes.StairsNorth);

        // Smooth Staircase DOWN from Z = 0.0 -> Z = -1.0 (walk West from (6, -7) across (5, -7) into cellar at (4, -7, Z=-1.0))
        Add(5, -7, -1.0f, WorldTileTypes.StairsEast);

        // 2. SECOND LEVEL (Z = 1.0): Overhanging Wood Balcony & Hall (X: 3..11, Y: -9..-2)
        for (var x = 3; x <= 11; x++)
        {
            for (var y = -9; y <= -2; y++)
            {
                // Leave open stairwell slot at (10, -5) where StairsNorth arrives, and (7, -8) where StairsWest rises to Z=2.0
                if ((x == 10 && y == -5) || (x == 7 && y == -8))
                {
                    continue;
                }

                Add(x, y, 1.0f, WorldTileTypes.WoodFloor);

                // Timber walls on North/West/East; scenic Railing overlooking the valley along South balcony (Y = -2)
                if (y == -9 || x == 3 || x == 11)
                {
                    Add(x, y, 1.0f, WorldTileTypes.WoodWall);
                }
                else if (y == -2)
                {
                    Add(x, y, 1.0f, WorldTileTypes.Railing);
                }
            }
        }

        // Guard railing on the west side of the ascending stairwell opening at (9, -5)
        Add(9, -5, 1.0f, WorldTileTypes.Railing);

        // Smooth Staircase UP from Z = 1.0 -> Z = 2.0 Watchtower (walk West from (8, -8) across (7, -8) onto (6, -8, Z=2.0))
        Add(7, -8, 1.0f, WorldTileTypes.StairsWest);

        // 3. THIRD LEVEL (Z = 2.0): Watchtower Overlook (X: 3..6, Y: -9..-6)
        for (var x = 3; x <= 6; x++)
        {
            for (var y = -9; y <= -6; y++)
            {
                Add(x, y, 2.0f, WorldTileTypes.WoodFloor);
                if (y == -9 && x <= 4)
                {
                    Add(x, y, 2.0f, WorldTileTypes.WoodWall);
                }
                else if (y == -6 || x == 3 || (x == 6 && y != -8))
                {
                    Add(x, y, 2.0f, WorldTileTypes.Railing);
                }
            }
        }

        // 4. UNDERGROUND CELLAR (Z = -1.0): Subterranean Spirit Chamber (X: 1..4, Y: -9..-5)
        for (var x = 0; x <= 5; x++)
        {
            for (var y = -10; y <= -4; y++)
            {
                if (x == 5 && y == -7)
                {
                    continue; // StairsEast sits here
                }

                var isPerimeter = x == 0 || x == 5 || y == -10 || y == -4;
                if (isPerimeter)
                {
                    Add(x, y, -1.0f, WorldTileTypes.StoneWall);
                }
                else
                {
                    Add(x, y, -1.0f, WorldTileTypes.StoneFloor);
                }
            }
        }

        // 5. RAISED MEDITATION PLINTH WEST OF SPAWN (Z = 0.25 outer step, Z = 0.50 inner dais — walk right up!)
        for (var x = -6; x <= -3; x++)
        {
            for (var y = -2; y <= 1; y++)
            {
                var isInner = x is -5 or -4 && y is -1 or 0;
                Add(x, y, isInner ? 0.50f : 0.25f, WorldTileTypes.StoneFloor);
            }
        }

        foreach (var node in BuildStarterResourceNodes(zoneId))
        {
            Add(node.TileX, node.TileY, node.Z, node.TileType);
        }

        return list;
    }

    /// <summary>
    /// Open-ground trees, rocks, boulders, and bushes around the valley spawn.
    /// Kept clear of the pavilion (negative Y) and the west meditation plinth.
    /// </summary>
    public static IReadOnlyList<WorldTile> BuildStarterResourceNodes(string zoneId = "StartingValley_Center")
    {
        var list = new List<WorldTile>();
        var now = DateTime.UtcNow;

        void Add(int x, int y, string type)
        {
            var maxHp = WorldTileTypes.GetDefaultMaxHealth(type);
            var groundZ = TerrainHeightmap.EvaluateBaseZ(zoneId, x + 0.5f, y + 0.5f);
            var placeZ = WorldTileTypes.SnapZ(
                WorldTileTypes.ResolveGroundedPropZ(type, 0f, groundZ));
            list.Add(new WorldTile
            {
                Id = Guid.NewGuid(),
                ZoneId = zoneId,
                TileX = x,
                TileY = y,
                Z = placeZ,
                TileType = type,
                Health = maxHp,
                MaxHealth = maxHp,
                UpdatedAt = now
            });
        }

        Add(5, 3, WorldTileTypes.Tree);
        Add(8, 4, WorldTileTypes.Tree);
        Add(6, 6, WorldTileTypes.Tree);
        Add(11, 5, WorldTileTypes.Tree);
        Add(4, 8, WorldTileTypes.Tree);
        Add(-9, 4, WorldTileTypes.Tree);
        Add(-11, 6, WorldTileTypes.Tree);
        Add(13, 3, WorldTileTypes.Tree);

        Add(4, 5, WorldTileTypes.Rock);
        Add(9, 3, WorldTileTypes.Rock);
        Add(7, 8, WorldTileTypes.Rock);
        Add(-8, 6, WorldTileTypes.Rock);
        Add(12, 7, WorldTileTypes.Rock);

        Add(14, 6, WorldTileTypes.Boulder);
        Add(-12, 5, WorldTileTypes.Boulder);
        Add(3, 7, WorldTileTypes.Boulder);

        Add(5, 5, WorldTileTypes.Bush);
        Add(7, 4, WorldTileTypes.Bush);
        Add(10, 6, WorldTileTypes.Bush);
        Add(6, 3, WorldTileTypes.Bush);
        Add(-10, 3, WorldTileTypes.Bush);
        Add(-8, 8, WorldTileTypes.Bush);
        Add(9, 7, WorldTileTypes.Bush);

        foreach (var flora in FloraCatalog.BuildStarterExtraFlora(zoneId))
        {
            list.Add(flora);
        }

        return list;
    }
}
