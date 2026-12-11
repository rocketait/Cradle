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

    private readonly record struct TileKey(string ZoneId, int TileX, int TileY, int ZKey);
    private readonly record struct ColumnKey(string ZoneId, int TileX, int TileY);
    private readonly record struct ZoneChunkKey(string ZoneId, ChunkCoord Chunk);

    private readonly Dictionary<TileKey, WorldTile> _tiles = new();
    private readonly Dictionary<ColumnKey, List<WorldTile>> _columns = new();
    private readonly Dictionary<ZoneChunkKey, HashSet<TileKey>> _chunkIndex = new();

    public int TileCount => _tiles.Count;

    public void LoadTiles(IEnumerable<WorldTile> tiles)
    {
        _tiles.Clear();
        _columns.Clear();
        _chunkIndex.Clear();

        foreach (var tile in tiles)
        {
            SetTile(tile.ZoneId, tile.TileX, tile.TileY, tile.Z, tile.TileType, tile.Id, tile.UpdatedAt);
        }
    }

    public WorldTile? SetTile(
        string zoneId,
        int tileX,
        int tileY,
        float z,
        string tileType,
        Guid? id = null,
        DateTime? updatedAt = null)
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

        if (_tiles.TryGetValue(key, out var existing))
        {
            existing.TileType = normalizedType;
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

        return tile.Clone();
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

        return true;
    }

    public IReadOnlyList<WorldTileSnapshot> GetTilesInNeighborhood(string zoneId, ChunkCoord centerChunk, int chunkRadius = 1)
    {
        var results = new List<WorldTileSnapshot>();
        for (var dx = -chunkRadius; dx <= chunkRadius; dx++)
        {
            for (var dy = -chunkRadius; dy <= chunkRadius; dy++)
            {
                var ck = new ZoneChunkKey(zoneId, new ChunkCoord(centerChunk.X + dx, centerChunk.Y + dy));
                if (!_chunkIndex.TryGetValue(ck, out var keys))
                {
                    continue;
                }

                foreach (var key in keys)
                {
                    if (_tiles.TryGetValue(key, out var tile))
                    {
                        results.Add(new WorldTileSnapshot(tile.TileX, tile.TileY, tile.Z, tile.TileType));
                    }
                }
            }
        }

        return results;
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
        }

        return maxRange;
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
                    if (tile.Z <= 0.05f && tile.Z + WorldTileTypes.StairRise >= -0.05f)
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

        // Implicit open valley ground plane at Z = 0.0 (replaced whenever a stair ramp occupies Z = 0 on this tile).
        if (!hasStairCoveringGround && !foundStair)
        {
            var groundDiff = MathF.Abs(0f - currentZ);
            if (groundDiff <= MaxStepHeight && groundDiff < bestScore)
            {
                chosenZ = 0f;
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

                    // Block when player's elevation overlaps this wall/railing's vertical span [tile.Z, tile.Z + height).
                    if (standingZ >= tile.Z - 0.18f && standingZ < tile.Z + blockerHeight - 0.12f)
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

        void Add(int x, int y, float z, string type) =>
            list.Add(new WorldTile
            {
                Id = Guid.NewGuid(),
                ZoneId = zoneId,
                TileX = x,
                TileY = y,
                Z = WorldTileTypes.SnapZ(z),
                TileType = type,
                UpdatedAt = now
            });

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

        return list;
    }
}
