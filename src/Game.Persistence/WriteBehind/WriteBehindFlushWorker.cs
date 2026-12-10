using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Game.Persistence.WriteBehind;

/// <summary>
/// Background worker that drains the <see cref="CharacterWriteBehindBuffer"/> channel,
/// batches pending character updates, and flushes all dirty state to SQL on graceful shutdown.
/// </summary>
public sealed class WriteBehindFlushWorker : BackgroundService
{
    private static readonly TimeSpan BatchWindow = TimeSpan.FromMilliseconds(250);

    private readonly CharacterWriteBehindBuffer _buffer;
    private readonly ILogger<WriteBehindFlushWorker> _logger;

    public WriteBehindFlushWorker(
        CharacterWriteBehindBuffer buffer,
        ILogger<WriteBehindFlushWorker> logger)
    {
        _buffer = buffer;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var reader = _buffer.Reader;
        var batchIds = new HashSet<Guid>();

        try
        {
            while (await reader.WaitToReadAsync(stoppingToken).ConfigureAwait(false))
            {
                batchIds.Clear();

                while (reader.TryRead(out var snapshot))
                {
                    batchIds.Add(snapshot.CharacterId);
                }

                // Short coalesce window groups bursts of updates into a single SQL batch.
                await Task.Delay(BatchWindow, stoppingToken).ConfigureAwait(false);

                while (reader.TryRead(out var snapshot))
                {
                    batchIds.Add(snapshot.CharacterId);
                }

                if (batchIds.Count > 0)
                {
                    await _buffer.FlushCharacterIdsAsync(batchIds, stoppingToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Expected during host shutdown; StopAsync performs the final flush.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in WriteBehindFlushWorker.");
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation("Flushing dirty state to SQL before shutdown.");
        await _buffer.FlushAllAsync(CancellationToken.None).ConfigureAwait(false);
    }
}
