using Game.Core.Models;
using Game.Core.Repositories;
using Game.Persistence.WriteBehind;
using Microsoft.EntityFrameworkCore;

namespace Game.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IAccountRepository"/>.
/// Account creations and deletions commit synchronously so immediate UI refreshes stay consistent with SQL.
/// </summary>
public sealed class AccountRepository : IAccountRepository
{
    private readonly IDbContextFactory<GameDbContext> _dbContextFactory;
    private readonly CharacterWriteBehindBuffer _writeBehindBuffer;

    public AccountRepository(
        IDbContextFactory<GameDbContext> dbContextFactory,
        CharacterWriteBehindBuffer writeBehindBuffer)
    {
        _dbContextFactory = dbContextFactory;
        _writeBehindBuffer = writeBehindBuffer;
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

    public async Task<bool> DeleteAccountAsync(Guid accountId, CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var account = await db.Accounts
            .FirstOrDefaultAsync(a => a.Id == accountId, ct)
            .ConfigureAwait(false);

        if (account is null)
        {
            return false;
        }

        // Explicitly load & remove child characters so both SQL Server and EF InMemory behave identically,
        // and evict them from the write-behind cache so no stale updates flush later.
        var characters = await db.Characters
            .Where(c => c.AccountId == accountId)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        if (characters.Count > 0)
        {
            _writeBehindBuffer.RemoveCharacters(characters.Select(c => c.Id));
            db.Characters.RemoveRange(characters);
        }

        db.Accounts.Remove(account);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return true;
    }
}
