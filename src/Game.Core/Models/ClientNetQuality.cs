namespace Game.Core.Models;

/// <summary>
/// Per-connection world-state budget preferred by the client (High / Mid / Low).
/// Controls send Hz, tile slice size, and drip cadence so phones can trade fidelity for smoother ping.
/// </summary>
public enum ClientNetQuality
{
    High = 0,
    Mid = 1,
    Low = 2
}

/// <summary>
/// Resolved send/chunk budgets for a <see cref="ClientNetQuality"/> preset.
/// Mid/Low stay close to High Hz so phones feel responsive; slices stay small to avoid stream storms.
/// </summary>
public static class ClientNetQualityBudgets
{
    public static ClientNetQuality Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return ClientNetQuality.Mid;
        }

        return Enum.TryParse<ClientNetQuality>(value.Trim(), ignoreCase: true, out var parsed)
            ? parsed
            : ClientNetQuality.Mid;
    }

    public static int ActiveSendHz(ClientNetQuality quality) => quality switch
    {
        ClientNetQuality.High => 10,
        ClientNetQuality.Low => 8,
        _ => 10
    };

    public static int IdleSendHz(ClientNetQuality quality) => quality switch
    {
        ClientNetQuality.High => 5,
        ClientNetQuality.Low => 4,
        _ => 5
    };

    /// <summary>Max world tiles packed into one SignalR message.</summary>
    public static int MaxTilesPerMessage(ClientNetQuality quality) => quality switch
    {
        ClientNetQuality.High => 40,
        ClientNetQuality.Low => 24,
        _ => 32
    };

    /// <summary>Sim ticks between pure tile-drip sends while a stream is draining.</summary>
    public static int TileDripIntervalTicks(ClientNetQuality quality, int tickRatePerSecond)
    {
        var hz = quality switch
        {
            ClientNetQuality.High => 20,
            ClientNetQuality.Low => 10,
            _ => 15
        };
        return Math.Max(1, (int)Math.Round(tickRatePerSecond / (double)hz));
    }
}
