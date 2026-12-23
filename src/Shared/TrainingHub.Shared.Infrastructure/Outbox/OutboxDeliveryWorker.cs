using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Application.IntegrationEvents;

namespace TrainingHub.Shared.Infrastructure.Outbox;

/// <summary>
/// The outbox's read side: a hosted service that drains the table on a timer and delivers each
/// message to its consumers — the worker ADR 0002 promised and ADR 0025 shapes.
/// </summary>
/// <remarks>
/// One instance runs in each API host, competing over the same table; the claim's lease and
/// <c>READPAST</c> make that a feature — two hosts drain twice as fast — rather than a race. The
/// envelopes and the ledger are read and written through a session of the worker's own, and the
/// consumers of each message run in a service scope opened for that message, as a request would, so
/// what a consumer leaves behind reaches neither the record of its failure nor the next message.
/// The loop survives everything except shutdown: a failing poll is logged and retried at the next tick, because a delivery
/// worker that dies on the first database hiccup delivers nothing at all.
/// <para>
/// One worker per outbox, each draining the table of its own context: a bounded context stages its
/// facts in an outbox of its own (ADR 0132), so a host that assembles two contexts runs two
/// workers. Generic for that reason, which also keeps them apart in the container, where a second
/// registration of one hosted service type would be dropped without a word.
/// </para>
/// </remarks>
/// <typeparam name="TContext">The context whose outbox this worker drains.</typeparam>
public sealed class OutboxDeliveryWorker<TContext>(
    IServiceScopeFactory scopeFactory,
    IOptions<OutboxOptions> options,
    TimeProvider timeProvider,
    ILogger<OutboxDeliveryWorker<TContext>> logger) : BackgroundService
    where TContext : DbContext
{
    // Stable for this worker's lifetime, unique across restarts: which claimant a row belonged to
    // must survive being read the morning after.
    private readonly string _claimant = $"{Environment.MachineName}/{Guid.CreateVersion7():N}";

    /// <summary>
    /// Polls until the host shuts down: drain the table, sleep one interval, repeat.
    /// </summary>
    /// <param name="stoppingToken">Signaled when the host is shutting down.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.PollInterval, timeProvider);

        try
        {
            do
            {
                await DrainAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown. A message caught mid-delivery is re-delivered once its lease lapses —
            // at-least-once means never having to finish on the way out.
        }
    }

    private async Task DrainAsync(CancellationToken stoppingToken)
    {
        try
        {
            int claimedCount;
            do
            {
                using var scope = scopeFactory.CreateScope();
                var processor = ProcessorOver(scope.ServiceProvider);

                claimedCount = await processor.ProcessBatchAsync(_claimant, stoppingToken);
            }
            while (claimedCount > 0);

            // Once the table is quiet, trim the delivered history past its retention. In here
            // rather than a janitor of its own: the worker that writes the history is the right
            // owner of trimming it, and a failing sweep lands in the same catch below (ADR 0033).
            using (var scope = scopeFactory.CreateScope())
            {
                var processor = ProcessorOver(scope.ServiceProvider);

                await processor.SweepDeliveredAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Only the host's own stop ends the loop. Any other cancellation is a dependency that
            // ran out of time, and lands in the catch below like every failing poll.
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Draining the outbox failed; the next poll retries.");
        }
    }

    // The processor of this worker's outbox, over a session no consumer saves through.
    private OutboxProcessor ProcessorOver(IServiceProvider scopedServices) =>
        ActivatorUtilities.CreateInstance<OutboxProcessor>(
            scopedServices,
            new OutboxSession(scopedServices.GetRequiredService<TContext>()),
            (FactDispatch)DispatchInItsOwnScopeAsync);

    // One scope per message. A consumer that fails in the middle of a save leaves its session
    // holding changes the database refused, and a session shared with the outbox would send them
    // again with the outcome, which would then never be recorded. The scope is the message's, not
    // the consumer's: two consumers of one fact still share it, so the second can meet what the
    // first left. That costs the fact an attempt, which is recorded, and no other message.
    private async Task<DispatchOutcome> DispatchInItsOwnScopeAsync(
        IntegrationEvent integrationEvent,
        IReadOnlySet<string> alreadyDelivered,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IntegrationEventDispatcher>()
            .DispatchAsync(integrationEvent, alreadyDelivered, cancellationToken);
    }
}
