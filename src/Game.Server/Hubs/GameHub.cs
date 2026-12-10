using Game.Core.Models;
using Game.Core.Repositories;
using Game.Core.Simulation;
using Game.Server.Contracts;
using Game.Server.Services;
using Microsoft.AspNetCore.SignalR;

namespace Game.Server.Hubs;

/// <summary>
/// SignalR hub mounted at <c>/gamehub</c> for live server heartbeats, authoritative movement input,
/// world state broadcasts, and player session entry/exit/disconnect flush cleanup.
/// </summary>
public sealed class GameHub : Hub
{
    public const string ServerStatusEvent = "ReceiveServerStatus";
    public const string WorldStateEvent = "ReceiveWorldState";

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

        // Immediately send current status so clients populate without waiting 1 second.
        await Clients.Caller
            .SendAsync(ServerStatusEvent, _gameLoop.BuildCurrentSnapshot())
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Attaches the chosen character to the live <see cref="TickEngine"/> session and spatial grid,
    /// records an updated <c>LastSeenAt</c>, and pushes an initial <see cref="WorldStateSnapshot"/>.
    /// </summary>
    public async Task<EnterWorldResult> EnterWorld(Guid characterId)
    {
        var character = await _playerRepository.GetByIdAsync(characterId).ConfigureAwait(false);
        if (character is null)
        {
            return new EnterWorldResult(false, "Character not found.", null);
        }

        // If this connection was already in-world with another character, flush its final coordinates first.
        if (_tickEngine.LeaveWorld(Context.ConnectionId, out var previousSession, out var previousCharacter) &&
            previousSession is not null)
        {
            await PersistAndFlushAsync(previousSession.CharacterId, previousCharacter, "SwitchCharacter")
                .ConfigureAwait(false);
        }

        character.LastSeenAt = DateTime.UtcNow;
        _playerRepository.MarkStateUpdated(character);

        _tickEngine.EnterWorld(Context.ConnectionId, character);

        _logger.LogInformation(
            "Character {CharacterName} ({CharacterId}) entered {ZoneId} at ({X:F1}, {Y:F1}) on {ConnectionId}.",
            character.Name,
            character.Id,
            character.ZoneId,
            character.X,
            character.Y,
            Context.ConnectionId);

        var initialSnapshot = _tickEngine.BuildWorldSnapshotForConnection(Context.ConnectionId);
        if (initialSnapshot is not null)
        {
            await Clients.Caller.SendAsync(WorldStateEvent, initialSnapshot).ConfigureAwait(false);
        }

        await BroadcastStatusAsync().ConfigureAwait(false);

        return new EnterWorldResult(
            true,
            $"Entered {character.ZoneId} as {character.Name}.",
            character);
    }

    /// <summary>
    /// Receives directional movement input from keyboard (WASD/Arrows) or mobile touch joystick.
    /// Sanitized and clamped on the server inside <see cref="TickEngine"/>.
    /// </summary>
    public void SendInput(float moveX, float moveY)
    {
        _tickEngine.SetPlayerInput(Context.ConnectionId, new MovementInput(moveX, moveY));
    }

    /// <summary>
    /// Detaches the active character from <see cref="TickEngine"/> and flushes its final position to SQL.
    /// </summary>
    public async Task LeaveWorld()
    {
        if (!_tickEngine.LeaveWorld(Context.ConnectionId, out var session, out var latestCharacter) ||
            session is null)
        {
            return;
        }

        await PersistAndFlushAsync(session.CharacterId, latestCharacter, "LeaveWorld").ConfigureAwait(false);
        await BroadcastStatusAsync().ConfigureAwait(false);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (_tickEngine.LeaveWorld(Context.ConnectionId, out var session, out var latestCharacter) &&
            session is not null)
        {
            _logger.LogInformation(
                "Connection {ConnectionId} disconnected; flushing state for {CharacterName} ({CharacterId}).",
                Context.ConnectionId,
                session.CharacterName,
                session.CharacterId);

            await PersistAndFlushAsync(session.CharacterId, latestCharacter, "Disconnect").ConfigureAwait(false);
            await BroadcastStatusAsync().ConfigureAwait(false);
        }

        await base.OnDisconnectedAsync(exception).ConfigureAwait(false);
    }

    private async Task PersistAndFlushAsync(
        Guid characterId,
        PlayerCharacter? latestCharacter,
        string reason)
    {
        var character = latestCharacter ?? await _playerRepository.GetByIdAsync(characterId).ConfigureAwait(false);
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
