using Game.Core.Models;

namespace Game.Core.Repositories;

/// <summary>
/// Storage-agnostic persistence contract for player accounts.
/// </summary>
public interface IAccountRepository
{
    Task<IReadOnlyList<Account>> GetAllAsync(CancellationToken ct = default);

    Task<Account?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<Account?> GetByDisplayNameAsync(string displayName, CancellationToken ct = default);

    /// <summary>
    /// Creates an account synchronously in SQL so immediate UI refreshes observe the new row.
    /// </summary>
    Task<Account> CreateAccountAsync(string displayName, bool isAdmin = false, CancellationToken ct = default);

    /// <summary>
    /// Updates whether the specified account holds admin permissions.
    /// Returns the updated account, or null if not found.
    /// </summary>
    Task<Account?> SetAdminStatusAsync(Guid accountId, bool isAdmin, CancellationToken ct = default);

    /// <summary>
    /// Ensures at least one admin account exists (e.g., seeding "TestAdmin" on a fresh database).
    /// </summary>
    Task<Account?> EnsureSeedAdminAsync(string displayName, CancellationToken ct = default);

    /// <summary>
    /// Advances the account's HighestStageReached if <paramref name="stage"/> outranks its current stage.
    /// </summary>
    Task UpdateHighestStageIfHigherAsync(Guid accountId, string stage, CancellationToken ct = default);

    /// <summary>
    /// Deletes an account and all of its characters synchronously from SQL.
    /// Returns false if the account does not exist.
    /// </summary>
    Task<bool> DeleteAccountAsync(Guid accountId, CancellationToken ct = default);
}
