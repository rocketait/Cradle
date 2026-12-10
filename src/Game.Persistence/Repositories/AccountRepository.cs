using Game.Core.Exceptions;
using Game.Core.Models;
using Game.Core.Repositories;
using Game.Persistence.WriteBehind;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Game.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IAccountRepository"/>.
/// Account creations, permission updates, and deletions commit synchronously so immediate UI refreshes stay consistent with SQL.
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
            .OrderByDescending(a => a.IsAdmin)
            .ThenByDescending(a => a.CreatedAt)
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

    public async Task<Account?> GetByDisplayNameAsync(string displayName, CancellationToken ct = default)
    {
        var trimmed = displayName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return null;
        }

        var normalized = trimmed.ToLowerInvariant();
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.DisplayName.ToLower() == normalized, ct)
            .ConfigureAwait(false);
    }

    public async Task<Account> CreateAccountAsync(
        string displayName,
        bool isAdmin = false,
        CancellationToken ct = default)
    {
        var trimmedName = displayName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            throw new ArgumentException("Display name is required.", nameof(displayName));
        }

        var normalized = trimmedName.ToLowerInvariant();
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);

        if (await db.Accounts.AnyAsync(a => a.DisplayName.ToLower() == normalized, ct).ConfigureAwait(false))
        {
            throw new DuplicateNameException("account", trimmedName);
        }

        var account = new Account
        {
            Id = Guid.NewGuid(),
            DisplayName = trimmedName,
            HighestStageReached = "Foundation",
            IsAdmin = isAdmin,
            CreatedAt = DateTime.UtcNow
        };

        db.Accounts.Add(account);

        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            throw new DuplicateNameException("account", trimmedName);
        }

        return account;
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627);

    public async Task<Account?> SetAdminStatusAsync(Guid accountId, bool isAdmin, CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var account = await db.Accounts
            .FirstOrDefaultAsync(a => a.Id == accountId, ct)
            .ConfigureAwait(false);

        if (account is null)
        {
            return null;
        }

        account.IsAdmin = isAdmin;
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return account;
    }

    public async Task<Account?> EnsureSeedAdminAsync(string displayName, CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        if (await db.Accounts.AnyAsync(a => a.IsAdmin, ct).ConfigureAwait(false))
        {
            return null;
        }

        var normalized = displayName.Trim().ToLowerInvariant();
        var existing = await db.Accounts
            .FirstOrDefaultAsync(a => a.DisplayName.ToLower() == normalized, ct)
            .ConfigureAwait(false);

        if (existing is not null)
        {
            existing.IsAdmin = true;
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return existing;
        }

        var seeded = new Account
        {
            Id = Guid.NewGuid(),
            DisplayName = displayName.Trim(),
            HighestStageReached = "Foundation",
            IsAdmin = true,
            CreatedAt = DateTime.UtcNow
        };

        db.Accounts.Add(seeded);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return seeded;
    }

    private static readonly string[] StageOrder = ["Foundation", "Copper", "Iron", "Jade", "Gold", "Lord"];

    public async Task UpdateHighestStageIfHigherAsync(Guid accountId, string stage, CancellationToken ct = default)
    {
        var newRank = Array.FindIndex(StageOrder, s => s.Equals(stage, StringComparison.OrdinalIgnoreCase));
        if (newRank < 0)
        {
            return;
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var account = await db.Accounts
            .FirstOrDefaultAsync(a => a.Id == accountId, ct)
            .ConfigureAwait(false);

        if (account is null)
        {
            return;
        }

        var currentRank = Array.FindIndex(
            StageOrder,
            s => s.Equals(account.HighestStageReached, StringComparison.OrdinalIgnoreCase));

        if (newRank > currentRank)
        {
            account.HighestStageReached = StageOrder[newRank];
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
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
