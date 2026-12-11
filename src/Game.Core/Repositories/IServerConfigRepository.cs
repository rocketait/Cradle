namespace Game.Core.Repositories;

/// <summary>
/// Storage-agnostic persistence contract for operational server configuration values.
/// </summary>
public interface IServerConfigRepository
{
    Task<string?> GetValueAsync(string key, CancellationToken ct = default);

    Task SetValueAsync(string key, string value, CancellationToken ct = default);

    Task SetValuesAsync(IReadOnlyDictionary<string, string> entries, CancellationToken ct = default);

    Task DeleteByPrefixAsync(string keyPrefix, CancellationToken ct = default);

    Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken ct = default);
}
