using Game.Core.Models;
using Game.Core.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Game.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IAccountRepository"/>.
/// Account creations commit synchronously so immediate UI refreshes observe new SQL rows.
/// </summary>
public sealed class AccountRepository : IAccountRepository
{
    private readonly IDbContextFactory<GameDbContext> _dbContextFactory;

    public AccountRepository(IDbContextFactory<GameDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<IReadOnlyList<Account>> GetAllAsync(CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.Accounts
            .AsNoTracking()
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<Account?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id, ct)
            .ConfigureAwait(false);
    }

    public async Task<Account> CreateAccountAsync(string displayName, CancellationToken ct = default)
    {
        var trimmedName = displayName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            throw new ArgumentException("Display name is required.", nameof(displayName));
        }

        var account = new Account
        {
            Id = Guid.NewGuid(),
            DisplayName = trimmedName,
            HighestStageReached = "Foundation",
            CreatedAt = DateTime.UtcNow
        };

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        db.Accounts.Add(account);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return account;
    }
}
