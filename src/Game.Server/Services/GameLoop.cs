using Game.Core.Models;
using Game.Core.Repositories;
using Game.Core.Simulation;
using Game.Persistence;
using Game.Server.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Game.Server.Services;

/// <summary>
/// Hosted service that drives <see cref="TickEngine"/> at its configured fixed tick rate,
/// broadcasts stage-filtered 3x3 chunk <see cref="WorldStateSnapshot"/> packets
/// (per-client High/Mid/Low send Hz + tile budgets; tiles streamed in capped slices; unchanged NPCs omitted),
/// checkpoints moved character coordinates into the write-behind cache, and broadcasts
/// a <see cref="ServerStatusSnapshot"/> heartbeat once every second.
/// </summary>
public sealed class GameLoop : BackgroundService
{
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(1);

    private readonly TickEngine _tickEngine;
    private readonly IPlayerRepository _playerRepository;
    private readonly IWorldTileRepository _worldTileRepository;
    private readonly IInventoryRepository _inventoryRepository;
    private readonly IDbContextFactory<GameDbContext> _dbContextFactory;
    private readonly IHubContext<GameHub> _hubContext;
    private readonly ILogger<GameLoop> _logger;

    private volatile bool _lastKnownDatabaseConnected = true;

    public GameLoop(
        TickEngine tickEngine,
        IPlayerRepository playerRepository,
        IWorldTileRepository worldTileRepository,
        IInventoryRepository inventoryRepository,
        IDbContextFactory<GameDbContext> dbContextFactory,
        IHubContext<GameHub> hubContext,
        ILogger<GameLoop> logger)
    {
        _tickEngine = tickEngine;
        _playerRepository = playerRepository;
        _worldTileRepository = worldTileRepository;
        _inventoryRepository = inventoryRepository;
        _dbContextFactory = dbContextFactory;
        _hubContext = hubContext;
        _logger = logger;
    }

    public bool LastKnownDatabaseConnected => _lastKnownDatabaseConnected;

    public ServerStatusSnapshot BuildCurrentSnapshot() =>
        _tickEngine.CreateStatusSnapshot(_lastKnownDatabaseConnected);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Starting GameLoop at {TickRate} ticks/sec.",
            _tickEngine.TickRatePerSecond);

        var tickTask = _tickEngine.RunAsync(stoppingToken, BroadcastWorldSnapshotsAsync);
        var heartbeatTask = RunHeartbeatAndCheckpointAsync(stoppingToken);

        await Task.WhenAll(tickTask, heartbeatTask).ConfigureAwait(false);
    }

    private async Task BroadcastWorldSnapshotsAsync(long _, CancellationToken ct)
    {
        var snapshots = _tickEngine.BuildWorldSnapshotsForAllPlayers();
        if (snapshots.Count == 0)
        {
            return;
        }

        var sendTasks = new Task[snapshots.Count];
        for (var i = 0; i < snapshots.Count; i++)
        {
            var (connectionId, snapshot) = snapshots[i];
            sendTasks[i] = _hubContext.Clients
                .Client(connectionId)
                .SendAsync(GameHub.WorldStateEvent, snapshot, ct);
        }

        await Task.WhenAll(sendTasks).ConfigureAwait(false);
    }

    private async Task RunHeartbeatAndCheckpointAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(HeartbeatInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                // Checkpoint any characters that moved during the last second into the write-behind queue.
                var movedCharacters = _tickEngine.DrainDirtyCharacters();
                foreach (var character in movedCharacters)
                {
                    _playerRepository.MarkStateUpdated(character);
                }

                // Persist any walls/floors damaged or broken and terrain vertices cratered by combat abilities.
                var (upsertedTiles, deletedTiles, crateredVertices) = _tickEngine.DrainDirtyWorldGeometry();
                foreach (var tile in upsertedTiles)
                {
                    await _worldTileRepository.UpsertAsync(tile, stoppingToken).ConfigureAwait(false);
                }
                foreach (var (zoneId, tx, ty, z) in deletedTiles)
                {
                    await _worldTileRepository.DeleteAsync(zoneId, tx, ty, z, stoppingToken).ConfigureAwait(false);
                }
                if (crateredVertices.Count > 0)
                {
                    await _worldTileRepository.UpsertTerrainVerticesAsync(crateredVertices, stoppingToken).ConfigureAwait(false);
                }

                // Persist moved carts/pack animals or updated inventory containers to SQL.
                var dirtyContainers = _tickEngine.DrainDirtyContainers();
                if (dirtyContainers.Count > 0)
                {
                    await _inventoryRepository.SaveContainersAsync(dirtyContainers, stoppingToken).ConfigureAwait(false);
                }

                foreach (var deletedId in _tickEngine.DrainDeletedContainerIds())
                {
                    await _inventoryRepository.DeleteContainerAsync(deletedId, stoppingToken).ConfigureAwait(false);
                }

                _lastKnownDatabaseConnected = await CheckDatabaseConnectivityAsync(stoppingToken)
                    .ConfigureAwait(false);

                var snapshot = BuildCurrentSnapshot();
                await _hubContext.Clients.All
                    .SendAsync(GameHub.ServerStatusEvent, snapshot, stoppingToken)
                    .ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Expected during graceful host shutdown.
        }
    }

    private async Task<bool> CheckDatabaseConnectivityAsync(CancellationToken ct)
    {
        try
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
            return await db.Database.CanConnectAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Database connectivity check failed.");
            return false;
        }
    }
}
