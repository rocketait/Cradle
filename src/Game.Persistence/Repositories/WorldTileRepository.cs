using Game.Core.Models;
using Game.Core.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Game.Persistence.Repositories;

/// <summary>
/// EF Core repository persisting 3D (X, Y, Z) world tiles (walls, floors, railings, stairs) in SQL Server.
/// </summary>
public sealed class WorldTileRepository : IWorldTileRepository
{
    private readonly IDbContextFactory<GameDbContext> _dbContextFactory;

    public WorldTileRepository(IDbContextFactory<GameDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<IReadOnlyList<WorldTile>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await db.WorldTiles
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<WorldTile>> GetByZoneAsync(string zoneId, CancellationToken cancellationToken = default)
    {
        var normalized = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await db.WorldTiles
            .AsNoTracking()
            .Where(t => t.ZoneId == normalized)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task UpsertAsync(WorldTile tile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tile);

        var snappedZ = WorldTileTypes.SnapZ(tile.Z);
        var normalizedType = WorldTileTypes.Normalize(tile.TileType);
        if (normalizedType == WorldTileTypes.Empty)
        {
            await DeleteAsync(tile.ZoneId, tile.TileX, tile.TileY, snappedZ, cancellationToken).ConfigureAwait(false);
            return;
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var existing = await db.WorldTiles
            .FirstOrDefaultAsync(
                t => t.ZoneId == tile.ZoneId &&
                     t.TileX == tile.TileX &&
                     t.TileY == tile.TileY &&
                     Math.Abs(t.Z - snappedZ) < 0.01f,
                cancellationToken)
            .ConfigureAwait(false);

        var defaultMax = WorldTileTypes.GetDefaultMaxHealth(normalizedType);
        var maxHp = tile.MaxHealth > 0f ? tile.MaxHealth : defaultMax;
        var hp = tile.Health > 0f ? MathF.Min(maxHp, tile.Health) : maxHp;

        if (existing is not null)
        {
            existing.TileType = normalizedType;
            existing.Health = hp;
            existing.MaxHealth = maxHp;
            existing.UpdatedAt = DateTime.UtcNow;
        }
        else
        {
            db.WorldTiles.Add(new WorldTile
            {
                Id = tile.Id == Guid.Empty ? Guid.NewGuid() : tile.Id,
                ZoneId = tile.ZoneId,
                TileX = tile.TileX,
                TileY = tile.TileY,
                Z = snappedZ,
                TileType = normalizedType,
                Health = hp,
                MaxHealth = maxHp,
                UpdatedAt = DateTime.UtcNow
            });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(
        string zoneId,
        int tileX,
        int tileY,
        float z,
        CancellationToken cancellationToken = default)
    {
        var snappedZ = WorldTileTypes.SnapZ(z);
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var existing = await db.WorldTiles
            .Where(t => t.ZoneId == zoneId &&
                        t.TileX == tileX &&
                        t.TileY == tileY &&
                        Math.Abs(t.Z - snappedZ) < 0.01f)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (existing.Count == 0)
        {
            return;
        }

        db.WorldTiles.RemoveRange(existing);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> DeleteByZoneAsync(string zoneId, CancellationToken cancellationToken = default)
    {
        var normalized = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var existing = await db.WorldTiles
            .Where(t => t.ZoneId == normalized)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (existing.Count == 0)
        {
            return 0;
        }

        db.WorldTiles.RemoveRange(existing);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return existing.Count;
    }

    public async Task<bool> SeedZoneIfEmptyAsync(
        string zoneId,
        IReadOnlyList<WorldTile> starterTiles,
        CancellationToken cancellationToken = default)
    {
        var normalized = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var anyExists = await db.WorldTiles
            .AnyAsync(t => t.ZoneId == normalized, cancellationToken)
            .ConfigureAwait(false);
        if (anyExists)
        {
            return false;
        }

        // Deduplicate by (ZoneId, TileX, TileY, ZKey) so the unique SQL index is always respected.
        var deduped = new Dictionary<(int X, int Y, int ZKey), WorldTile>();
        foreach (var tile in starterTiles)
        {
            var snappedZ = WorldTileTypes.SnapZ(tile.Z);
            var key = (tile.TileX, tile.TileY, WorldTileTypes.ToZKey(snappedZ));
            deduped[key] = new WorldTile
            {
                Id = tile.Id == Guid.Empty ? Guid.NewGuid() : tile.Id,
                ZoneId = normalized,
                TileX = tile.TileX,
                TileY = tile.TileY,
                Z = snappedZ,
                TileType = WorldTileTypes.Normalize(tile.TileType),
                UpdatedAt = DateTime.UtcNow
            };
        }

        db.WorldTiles.AddRange(deduped.Values);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<int> SeedMissingTilesAsync(
        string zoneId,
        IReadOnlyList<WorldTile> tiles,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        var normalized = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var existing = await db.WorldTiles
            .AsNoTracking()
            .Where(t => t.ZoneId == normalized)
            .Select(t => new { t.TileX, t.TileY, t.Z })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var occupied = existing
            .Select(t => (t.TileX, t.TileY, WorldTileTypes.ToZKey(t.Z)))
            .ToHashSet();

        var added = new List<WorldTile>();
        foreach (var tile in tiles)
        {
            var snappedZ = WorldTileTypes.SnapZ(tile.Z);
            var key = (tile.TileX, tile.TileY, WorldTileTypes.ToZKey(snappedZ));
            if (!occupied.Add(key))
            {
                continue;
            }

            var type = WorldTileTypes.Normalize(tile.TileType);
            if (type == WorldTileTypes.Empty)
            {
                continue;
            }

            var maxHp = tile.MaxHealth > 0f ? tile.MaxHealth : WorldTileTypes.GetDefaultMaxHealth(type);
            var hp = tile.Health > 0f ? MathF.Min(maxHp, tile.Health) : maxHp;
            added.Add(new WorldTile
            {
                Id = tile.Id == Guid.Empty ? Guid.NewGuid() : tile.Id,
                ZoneId = normalized,
                TileX = tile.TileX,
                TileY = tile.TileY,
                Z = snappedZ,
                TileType = type,
                Health = hp,
                MaxHealth = maxHp,
                UpdatedAt = DateTime.UtcNow
            });
        }

        if (added.Count == 0)
        {
            return 0;
        }

        db.WorldTiles.AddRange(added);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return added.Count;
    }

    public async Task<IReadOnlyList<TerrainVertex>> GetAllTerrainVerticesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await db.TerrainVertices
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task UpsertTerrainVerticesAsync(
        IReadOnlyList<TerrainVertex> vertices,
        CancellationToken cancellationToken = default)
    {
        if (vertices.Count == 0)
        {
            return;
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        foreach (var v in vertices)
        {
            var snappedZ = WorldTileTypes.SnapZ(v.Z);
            var existing = await db.TerrainVertices
                .FirstOrDefaultAsync(
                    t => t.ZoneId == v.ZoneId && t.VertexX == v.VertexX && t.VertexY == v.VertexY,
                    cancellationToken)
                .ConfigureAwait(false);

            if (existing is not null)
            {
                existing.Z = snappedZ;
                existing.UpdatedAt = DateTime.UtcNow;
            }
            else
            {
                db.TerrainVertices.Add(new TerrainVertex
                {
                    Id = v.Id == Guid.Empty ? Guid.NewGuid() : v.Id,
                    ZoneId = v.ZoneId,
                    VertexX = v.VertexX,
                    VertexY = v.VertexY,
                    Z = snappedZ,
                    UpdatedAt = DateTime.UtcNow
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteTerrainVerticesAsync(
        string zoneId,
        IReadOnlyList<(int X, int Y)> coords,
        CancellationToken cancellationToken = default)
    {
        if (coords.Count == 0)
        {
            return;
        }

        var normalized = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        foreach (var (vx, vy) in coords)
        {
            var existing = await db.TerrainVertices
                .Where(t => t.ZoneId == normalized && t.VertexX == vx && t.VertexY == vy)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (existing.Count > 0)
            {
                db.TerrainVertices.RemoveRange(existing);
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
