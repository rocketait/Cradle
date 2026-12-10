namespace Game.Core.Models;

/// <summary>
/// Represents a player account that owns one or more characters and tracks account-wide legacy progression.
/// </summary>
public sealed class Account
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// Highest advancement stage reached across any character on this account (unlocks future starting origins).
    /// </summary>
    public string HighestStageReached { get; set; } = "Foundation";

    /// <summary>
    /// Grants access to the <c>/admin</c> dashboard and <c>/api/admin/*</c> endpoints.
    /// </summary>
    public bool IsAdmin { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
