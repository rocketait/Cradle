using Game.Core.Models;
using Game.Core.Simulation;
using Game.Persistence;
using Game.Server.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Game.Server.Services;

/// <summary>
/// Hosted service that drives <see cref="TickEngine"/> at its configured fixed tick rate and
/// broadcasts a <see cref="ServerStatusSnapshot"/> heartbeat over SignalR once every second.
/// </summary>
public sealed class GameLoop : BackgroundService
{
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(1);

    private readonly TickEngine _tickEngine;
    private readonly IDbContextFactory<GameDbContext> _dbContextFactory;
    private readonly IHubContext<GameHub> _hubContext;
    private readonly ILogger<GameLoop> _logger;

    private volatile bool _lastKnownDatabaseConnected = true;

    public GameLoop(
        TickEngine tickEngine,
        IDbContextFactory<GameDbContext> dbContextFactory,
        IHubContext<GameHub> hubContext,
        ILogger<GameLoop> logger)
    {
        _tickEngine = tickEngine;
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

        var tickTask = _tickEngine.RunAsync(stoppingToken);
        var heartbeatTask = RunHeartbeatBroadcastAsync(stoppingToken);

        await Task.WhenAll(tickTask, heartbeatTask).ConfigureAwait(false);
    }

    private async Task RunHeartbeatBroadcastAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(HeartbeatInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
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
