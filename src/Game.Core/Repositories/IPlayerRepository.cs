using Game.Core.Models;

namespace Game.Core.Repositories;

/// <summary>
/// Storage-agnostic persistence contract for player characters, combining synchronous creation
/// with memory-first write-behind flushing for in-world state mutations.
/// </summary>
public interface IPlayerRepository
{
    Task<IReadOnlyList<PlayerCharacter>> GetByAccountIdAsync(Guid accountId, CancellationToken ct = default);

    Task<PlayerCharacter?> GetByIdAsync(Guid characterId, CancellationToken ct = default);

    Task<PlayerCharacter?> GetByNameAsync(string name, CancellationToken ct = default);

    /// <summary>
    /// Creates a character synchronously in SQL and primes the in-memory cache so UI refreshes see it immediately.
    /// </summary>
    Task<PlayerCharacter> CreateCharacterAsync(
        Guid accountId,
        string name,
        string startingZoneId = "StartingValley_Center",
        string? clanId = null,
        string? schoolId = null,
        CancellationToken ct = default);

    /// <summary>
    /// Updates the in-memory character cache and queues an immutable snapshot for write-behind SQL persistence.
    /// </summary>
    void MarkStateUpdated(PlayerCharacter character);

    /// <summary>
    /// Flushes any pending dirty state for a specific character (e.g., on client disconnect or LeaveWorld).
    /// </summary>
    Task FlushCharacterAsync(Guid characterId, CancellationToken ct = default);

    /// <summary>
    /// Flushes all pending dirty character state to SQL (e.g., during graceful server shutdown).
    /// </summary>
    Task FlushAllAsync(CancellationToken ct = default);

    /// <summary>
    /// Deletes a character synchronously from SQL and evicts it from the write-behind cache.
    /// Returns false if the character does not exist.
    /// </summary>
    Task<bool> DeleteCharacterAsync(Guid characterId, CancellationToken ct = default);
}
