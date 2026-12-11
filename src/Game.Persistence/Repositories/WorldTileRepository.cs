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

        if (existing is not null)
        {
            existing.TileType = normalizedType;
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
}
