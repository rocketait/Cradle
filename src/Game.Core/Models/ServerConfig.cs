namespace Game.Core.Models;

/// <summary>
/// Key-value operational configuration row persisted in SQL for server settings.
/// </summary>
public sealed class ServerConfig
{
    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
