using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Application.Settlements;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Settlements;

/// <summary>
/// A hosted service that presumes, on a timer, the occurrences nobody attested, and completes the sessions
/// whose every occurrence has an outcome (ADR 0145).
/// </summary>
/// <remarks>
/// <para>
/// One instance runs in each API host, as the settlement of enrollments does (ADR 0121), and decides
/// nothing: each batch runs <see cref="AttendanceSettlement"/> in a service scope of its own, as a
/// request would, and the domain decides. Two hosts settling the same batch at once meet on the
/// versions; the one that loses has nothing left to do at its next poll, so the lost race is
/// expected and noted, not reported as a failure.
/// </para>
/// <para>
/// The loop survives everything except shutdown: a failing poll is logged and retried at the next
/// tick, because a worker that dies on the first database hiccup settles nothing at all.
/// </para>
/// </remarks>
/// <param name="scopeFactory">Opens the scope each batch runs in.</param>
/// <param name="options">The cadence and the batch size.</param>
/// <param name="timeProvider">The clock the timer runs on.</param>
/// <param name="logger">Where a failed poll is written.</param>
public sealed class AttendanceSettlementWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<AttendanceSettlementOptions> options,
    TimeProvider timeProvider,
    ILogger<AttendanceSettlementWorker> logger) : BackgroundService
{
    /// <summary>
    /// Polls until the host shuts down: settle what is due, sleep one interval, repeat.
    /// </summary>
    /// <param name="stoppingToken">Signaled when the host is shutting down.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.PollInterval, timeProvider);

        try
        {
            do
            {
                await SettleDueAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown. A batch caught mid-settlement was not committed, and is due again at the
            // next start.
        }
    }

    private async Task SettleDueAsync(CancellationToken stoppingToken)
    {
        var batchSize = options.Value.BatchSize;

        try
        {
            int settled;
            do
            {
                using var scope = scopeFactory.CreateScope();
                var settlement = scope.ServiceProvider.GetRequiredService<AttendanceSettlement>();

                settled = await settlement.SettleDueAsync(batchSize, stoppingToken);
            }
            while (settled >= batchSize);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Only the host's own stop ends the loop. Any other cancellation is a dependency that ran
            // out of time, and lands in the catch below like every failing poll.
            throw;
        }
        catch (ConcurrencyConflictException exception)
        {
            logger.LogInformation(
                exception,
                "Another request changed a sheet or a session of this batch first; the next poll settles what is still due.");
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Attendance settlement failed. The next poll will retry.");
        }
    }
}
