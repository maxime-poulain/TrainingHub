using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Application.Settlements;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Settlements;

/// <summary>
/// A hosted service that gives back, on a timer, the places nobody confirmed for a make-up class in
/// time, holds the sessions whose enrollment has closed to their minimum of participants, then offers
/// the seats of the sessions that open soon to the members who waited (ADR 0121, ADR 0211, ADR 0213).
/// </summary>
/// <remarks>
/// <para>
/// One instance runs in each API host, as the outbox's worker does (ADR 0025), and decides nothing:
/// each batch runs <see cref="EnrollmentSettlement"/> in a service scope of its own, as a request
/// would, and the domain decides. Two hosts settling the same batch at once meet on the sessions'
/// versions; the one that loses has nothing left to do at its next poll, so the lost race is
/// expected and noted, not reported as a failure.
/// </para>
/// <para>
/// The lapsed places come first, so that a place given back can still be offered to the waiting list
/// before its enrollment is settled. Each session that holds one has a scope and a save of its own:
/// one that fails is noted and waits for the next poll, and neither the others nor the closed
/// enrollments wait with it.
/// </para>
/// <para>
/// The members who waited come last: by then an unanswered offer has ended and its seat is free for
/// the next one, and a session that has just begun has kept its requests.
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
public sealed class EnrollmentSettlementWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<EnrollmentSettlementOptions> options,
    TimeProvider timeProvider,
    ILogger<EnrollmentSettlementWorker> logger) : BackgroundService
{
    /// <summary>
    /// Polls until the host shuts down: give back what lapsed, settle what is due, serve who waited, sleep one
    /// interval, repeat.
    /// </summary>
    /// <param name="stoppingToken">Signaled when the host is shutting down.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.PollInterval, timeProvider);

        try
        {
            do
            {
                await SettleEachAsync<MakeUpSettlement>("Giving back the places nobody confirmed",
                    (settlement, token) => settlement.FindDueAsync(token),
                    (settlement, id, token) => settlement.SettleAsync(id, token), stoppingToken);
                await AttemptAsync("Settling the closed enrollments", SettleDueAsync, stoppingToken);
                await SettleEachAsync<WaitingPrioritySettlement>("Offering seats to the members who waited",
                    (settlement, token) => settlement.FindDueAsync(token),
                    (settlement, id, token) => settlement.SettleAsync(id, token), stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown. A batch caught mid-settlement was not committed, and is due again at the
            // next start.
        }
    }

    // One session that fails is noted and waits for the next poll, and the others go on.
    private async Task SettleEachAsync<TSettlement>(
        string step,
        Func<TSettlement, CancellationToken, Task<IReadOnlyList<TrainingSessionId>>> findDue,
        Func<TSettlement, TrainingSessionId, CancellationToken, Task> settle,
        CancellationToken stoppingToken)
        where TSettlement : notnull
    {
        IReadOnlyList<TrainingSessionId> due = [];
        await AttemptAsync(step, token => InAScopeAsync<TSettlement>(async settlement => due = await findDue(settlement, token)), stoppingToken);

        foreach (var id in due)
        {
            await AttemptAsync(step, token => InAScopeAsync<TSettlement>(settlement => settle(settlement, id, token)), stoppingToken);
        }
    }

    private async Task InAScopeAsync<TSettlement>(Func<TSettlement, Task> work)
        where TSettlement : notnull
    {
        await using var scope = scopeFactory.CreateAsyncScope();

        await work(scope.ServiceProvider.GetRequiredService<TSettlement>());
    }

    private async Task SettleDueAsync(CancellationToken stoppingToken)
    {
        var batchSize = options.Value.BatchSize;
        int settled;
        do
        {
            using var scope = scopeFactory.CreateScope();
            var settlement = scope.ServiceProvider.GetRequiredService<EnrollmentSettlement>();

            settled = await settlement.SettleDueAsync(batchSize, stoppingToken);
        }
        while (settled == batchSize);
    }

    private async Task AttemptAsync(string step, Func<CancellationToken, Task> work, CancellationToken stoppingToken)
    {
        try
        {
            await work(stoppingToken);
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
                "Another request changed a session of this batch first; the next poll settles what is still due.");
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "{Step} failed; the next poll retries.", step);
        }
    }
}
