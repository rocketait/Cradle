using Game.Core.Models;

namespace Game.Core.Repositories;

/// <summary>
/// Data access contract for persistent 3D (X, Y, Z) world tiles (walls, floors, railings, directional stair ramps).
/// </summary>
public interface IWorldTileRepository
{
    Task<IReadOnlyList<WorldTile>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WorldTile>> GetByZoneAsync(string zoneId, CancellationToken cancellationToken = default);

    Task UpsertAsync(WorldTile tile, CancellationToken cancellationToken = default);

    Task DeleteAsync(string zoneId, int tileX, int tileY, float z, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes every tile in a zone (used for one-shot redesign reseeds such as Wei village v2).
    /// </summary>
    Task<int> DeleteByZoneAsync(string zoneId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Seeds starter world structures only when no tiles exist yet in SQL for that zone.
    /// </summary>
    Task<bool> SeedZoneIfEmptyAsync(
        string zoneId,
        IReadOnlyList<WorldTile> starterTiles,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Inserts tiles whose (X, Y, Z) cell is still empty. Does not overwrite player-built geometry.
    /// </summary>
    Task<int> SeedMissingTilesAsync(
        string zoneId,
        IReadOnlyList<WorldTile> tiles,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TerrainVertex>> GetAllTerrainVerticesAsync(CancellationToken cancellationToken = default);

    Task UpsertTerrainVerticesAsync(
        IReadOnlyList<TerrainVertex> vertices,
        CancellationToken cancellationToken = default);

    Task DeleteTerrainVerticesAsync(
        string zoneId,
        IReadOnlyList<(int X, int Y)> coords,
        CancellationToken cancellationToken = default);
}
