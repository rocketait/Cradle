using Game.Core.Models;
using Game.Core.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Game.Persistence.Repositories;

/// <summary>
/// EF Core repository persisting SQL-backed Vital Aura sources (<c>dbo.AuraSources</c>).
/// </summary>
public sealed class AuraSourceRepository : IAuraSourceRepository
{
    private readonly IDbContextFactory<GameDbContext> _dbContextFactory;

    public AuraSourceRepository(IDbContextFactory<GameDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<IReadOnlyList<WorldAuraSource>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await db.AuraSources
            .AsNoTracking()
            .OrderBy(s => s.ZoneId)
            .ThenBy(s => s.Z)
            .ThenBy(s => s.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<WorldAuraSource>> GetByZoneAsync(
        string zoneId,
        CancellationToken cancellationToken = default)
    {
        var normalized = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await db.AuraSources
            .AsNoTracking()
            .Where(s => s.ZoneId == normalized)
            .OrderBy(s => s.Z)
            .ThenBy(s => s.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<WorldAuraSource> UpsertAsync(
        WorldAuraSource source,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        var copy = source.Clone();
        if (copy.Id == Guid.Empty)
        {
            copy.Id = Guid.NewGuid();
        }
        copy.UpdatedAt = DateTime.UtcNow;

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var existing = await db.AuraSources
            .FirstOrDefaultAsync(s => s.Id == copy.Id, cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
        {
            existing.ZoneId = copy.ZoneId;
            existing.Name = copy.Name;
            existing.SourceKind = copy.SourceKind;
            existing.X = copy.X;
            existing.Y = copy.Y;
            existing.Z = copy.Z;
            existing.Aspect = copy.Aspect;
            existing.SecondaryAspect = copy.SecondaryAspect;
            existing.SecondaryRatio = copy.SecondaryRatio;
            existing.PeakDensity = copy.PeakDensity;
            existing.PeakAmount = copy.PeakAmount;
            existing.Radius = copy.Radius;
            existing.RegenPerSecond = copy.RegenPerSecond;
            existing.IsActive = copy.IsActive;
            existing.UpdatedAt = copy.UpdatedAt;
        }
        else
        {
            db.AuraSources.Add(copy);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return copy;
    }

    public async Task<bool> DeleteAsync(Guid sourceId, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var existing = await db.AuraSources
            .FirstOrDefaultAsync(s => s.Id == sourceId, cancellationToken)
            .ConfigureAwait(false);
        if (existing is null)
        {
            return false;
        }

        db.AuraSources.Remove(existing);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> SeedZoneIfEmptyAsync(
        string zoneId,
        IReadOnlyList<WorldAuraSource> starterSources,
        CancellationToken cancellationToken = default)
    {
        var normalized = string.IsNullOrWhiteSpace(zoneId) ? "StartingValley_Center" : zoneId.Trim();
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var anyExists = await db.AuraSources
            .AnyAsync(s => s.ZoneId == normalized, cancellationToken)
            .ConfigureAwait(false);
        if (anyExists)
        {
            return false;
        }

        foreach (var src in starterSources)
        {
            var copy = src.Clone();
            if (copy.Id == Guid.Empty)
            {
                copy.Id = Guid.NewGuid();
            }
            copy.ZoneId = normalized;
            copy.UpdatedAt = DateTime.UtcNow;
            db.AuraSources.Add(copy);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
