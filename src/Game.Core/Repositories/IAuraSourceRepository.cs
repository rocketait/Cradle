using Game.Core.Models;

namespace Game.Core.Repositories;

/// <summary>
/// Data access contract for SQL-persisted Vital Aura sources (<c>dbo.AuraSources</c>).
/// </summary>
public interface IAuraSourceRepository
{
    Task<IReadOnlyList<WorldAuraSource>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WorldAuraSource>> GetByZoneAsync(string zoneId, CancellationToken cancellationToken = default);

    Task<WorldAuraSource> UpsertAsync(WorldAuraSource source, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(Guid sourceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Seeds initial starter aura sources only when no rows exist yet in SQL for that zone.
    /// </summary>
    Task<bool> SeedZoneIfEmptyAsync(
        string zoneId,
        IReadOnlyList<WorldAuraSource> starterSources,
        CancellationToken cancellationToken = default);
}
