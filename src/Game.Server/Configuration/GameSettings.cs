namespace Game.Server.Configuration;

/// <summary>
/// Strongly-typed configuration bound from the "GameSettings" section of appsettings.json.
/// </summary>
public sealed class GameSettings
{
    public const string SectionName = "GameSettings";

    public int TickRatePerSecond { get; set; } = 30;

    public string StartingZoneId { get; set; } = "StartingValley_Center";
}
