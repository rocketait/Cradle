using Game.Core.Repositories;
using Game.Core.Simulation;
using Game.Server.Contracts;
using Game.Server.Services;
using Microsoft.AspNetCore.SignalR;

namespace Game.Server.Hubs;

/// <summary>
/// SignalR hub mounted at <c>/gamehub</c> for live server heartbeat broadcasts and
/// player world session entry, exit, and disconnect flush cleanup.
/// </summary>
public sealed class GameHub : Hub
{
    public const string ServerStatusEvent = "ReceiveServerStatus";

    private readonly TickEngine _tickEngine;
    private readonly IPlayerRepository _playerRepository;
    private readonly GameLoop _gameLoop;
    private readonly ILogger<GameHub> _logger;

    public GameHub(
        TickEngine tickEngine,
        IPlayerRepository playerRepository,
        GameLoop gameLoop,
        ILogger<GameHub> logger)
    {
        _tickEngine = tickEngine;
        _playerRepository = playerRepository;
        _gameLoop = gameLoop;
        _logger = logger;
    }

    public override async Task OnConnectedAsync()
    {
        await base.OnConnectedAsync().ConfigureAwait(false);

        // Immediately send current status so the client's top bar populates without waiting 1 second.
        await Clients.Caller
            .SendAsync(ServerStatusEvent, _gameLoop.BuildCurrentSnapshot())
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Attaches the chosen character to the live <see cref="TickEngine"/> session and records
    /// an updated <c>LastSeenAt</c> timestamp via the write-behind cache.
    /// </summary>
    public async Task<EnterWorldResult> EnterWorld(Guid characterId)
    {
        var character = await _playerRepository.GetByIdAsync(characterId).ConfigureAwait(false);
        if (character is null)
        {
            return new EnterWorldResult(false, "Character not found.", null);
        }

        // If this connection was already in-world with another character, flush the prior character first.
        if (_tickEngine.LeaveWorld(Context.ConnectionId, out var previousSession) && previousSession is not null)
        {
            await _playerRepository.FlushCharacterAsync(previousSession.CharacterId).ConfigureAwait(false);
        }

        character.LastSeenAt = DateTime.UtcNow;
        _playerRepository.MarkStateUpdated(character);

        _tickEngine.EnterWorld(Context.ConnectionId, character);

        _logger.LogInformation(
            "Character {CharacterName} ({CharacterId}) entered {ZoneId} on connection {ConnectionId}.",
            character.Name,
            character.Id,
            character.ZoneId,
            Context.ConnectionId);

        await BroadcastStatusAsync().ConfigureAwait(false);

        return new EnterWorldResult(
            true,
            $"Entered {character.ZoneId} as {character.Name}.",
            character);
    }

    /// <summary>
    /// Detaches the active character from <see cref="TickEngine"/> and flushes dirty state to SQL.
    /// </summary>
    public async Task LeaveWorld()
    {
        if (!_tickEngine.LeaveWorld(Context.ConnectionId, out var session) || session is null)
        {
            return;
        }

        await TouchAndFlushSessionAsync(session.CharacterId, "LeaveWorld").ConfigureAwait(false);
        await BroadcastStatusAsync().ConfigureAwait(false);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (_tickEngine.LeaveWorld(Context.ConnectionId, out var session) && session is not null)
        {
            _logger.LogInformation(
                "Connection {ConnectionId} disconnected; flushing state for {CharacterName} ({CharacterId}).",
                Context.ConnectionId,
                session.CharacterName,
                session.CharacterId);

            await TouchAndFlushSessionAsync(session.CharacterId, "Disconnect").ConfigureAwait(false);
            await BroadcastStatusAsync().ConfigureAwait(false);
        }

        await base.OnDisconnectedAsync(exception).ConfigureAwait(false);
    }

    private async Task TouchAndFlushSessionAsync(Guid characterId, string reason)
    {
        var character = await _playerRepository.GetByIdAsync(characterId).ConfigureAwait(false);
        if (character is not null)
        {
            character.LastSeenAt = DateTime.UtcNow;
            _playerRepository.MarkStateUpdated(character);
        }

        await _playerRepository.FlushCharacterAsync(characterId).ConfigureAwait(false);
        _logger.LogDebug("Completed {Reason} flush for character {CharacterId}.", reason, characterId);
    }

    private Task BroadcastStatusAsync() =>
        Clients.All.SendAsync(ServerStatusEvent, _gameLoop.BuildCurrentSnapshot());
}
