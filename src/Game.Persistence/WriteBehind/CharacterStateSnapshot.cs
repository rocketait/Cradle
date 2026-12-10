namespace Game.Persistence.WriteBehind;

/// <summary>
/// Immutable snapshot of mutable character fields captured at the <see cref="System.Threading.Channels.Channel{T}"/>
/// boundary so the background flush worker never reads live mutable simulation state.
/// </summary>
public sealed record CharacterStateSnapshot(
    Guid CharacterId,
    string Stage,
    string ZoneId,
    float X,
    float Y,
    DateTime LastSeenAt,
    int NextVersion);
