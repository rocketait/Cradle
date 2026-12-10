using Game.Core.Models;

namespace Game.Core.Repositories;

/// <summary>
/// Storage-agnostic persistence contract for player accounts.
/// </summary>
public interface IAccountRepository
{
    Task<IReadOnlyList<Account>> GetAllAsync(CancellationToken ct = default);

    Task<Account?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Creates an account synchronously in SQL so immediate UI refreshes observe the new row.
    /// </summary>
    Task<Account> CreateAccountAsync(string displayName, CancellationToken ct = default);

    /// <summary>
    /// Deletes an account and all of its characters synchronously from SQL.
    /// Returns false if the account does not exist.
    /// </summary>
    Task<bool> DeleteAccountAsync(Guid accountId, CancellationToken ct = default);
}
