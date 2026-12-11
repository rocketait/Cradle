using Game.Core.Models;
using Game.Core.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Game.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IServerConfigRepository"/>.
/// </summary>
public sealed class ServerConfigRepository : IServerConfigRepository
{
    private readonly IDbContextFactory<GameDbContext> _dbContextFactory;

    public ServerConfigRepository(IDbContextFactory<GameDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<string?> GetValueAsync(string key, CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var entry = await db.ServerConfigs
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == key, ct)
            .ConfigureAwait(false);

        return entry?.Value;
    }

    public async Task SetValueAsync(string key, string value, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var existing = await db.ServerConfigs
            .FirstOrDefaultAsync(s => s.Key == key, ct)
            .ConfigureAwait(false);

        if (existing is null)
        {
            db.ServerConfigs.Add(new ServerConfig
            {
                Key = key,
                Value = value,
                UpdatedAt = DateTime.UtcNow
            });
        }
        else
        {
            existing.Value = value;
            existing.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task SetValuesAsync(IReadOnlyDictionary<string, string> entries, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count == 0)
        {
            return;
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var keys = entries.Keys.Where(k => !string.IsNullOrWhiteSpace(k)).ToList();
        var existingRows = await db.ServerConfigs
            .Where(s => keys.Contains(s.Key))
            .ToDictionaryAsync(s => s.Key, StringComparer.OrdinalIgnoreCase, ct)
            .ConfigureAwait(false);

        var now = DateTime.UtcNow;
        foreach (var (key, value) in entries)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            if (existingRows.TryGetValue(key, out var existing))
            {
                existing.Value = value;
                existing.UpdatedAt = now;
            }
            else
            {
                db.ServerConfigs.Add(new ServerConfig
                {
                    Key = key,
                    Value = value,
                    UpdatedAt = now
                });
            }
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task DeleteByPrefixAsync(string keyPrefix, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyPrefix);

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var toDelete = await db.ServerConfigs
            .Where(s => s.Key.StartsWith(keyPrefix))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        if (toDelete.Count > 0)
        {
            db.ServerConfigs.RemoveRange(toDelete);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.ServerConfigs
            .AsNoTracking()
            .ToDictionaryAsync(s => s.Key, s => s.Value, StringComparer.OrdinalIgnoreCase, ct)
            .ConfigureAwait(false);
    }
}
