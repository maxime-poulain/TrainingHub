using System.Diagnostics;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace TrainingHub.Shared.Infrastructure.Outbox;

/// <summary>
/// Delivers one pass of outbox messages: claim one under a lease, dispatch it, record the outcome
/// on its envelope, then claim the next.
/// </summary>
/// <remarks>
/// The claim is a single <c>UPDATE … OUTPUT</c> against the oldest unprocessed row, and it is what
/// makes several workers — one per host, as ADR 0002 promised — safe against each other:
/// <c>READPAST</c> makes competing claimants skip each other's locked rows instead of queueing on
/// them, and the claim writes a lease (<c>ClaimedUntil</c>). A message is claimed only when it is
/// about to be delivered, and the lease is renewed for as long as its consumers run, so a lease
/// lapses when its worker stopped or could no longer write, and the row returns to the pool. The
/// lease is also the envelope's concurrency token: a worker whose message another has claimed since
/// records nothing about it (ADR 0228). Each outcome is saved as it happens and settled per
/// consumer: every success lands in the delivery ledger in that same save, so a crash or a failing
/// neighbor re-runs at most the consumers of the message in flight that had not yet settled — the
/// platform-side half of the deduplication ADR 0024 promised on the envelope's id (ADR 0025,
/// ADR 0034). The session is the outbox's alone: the dispatch runs the consumers through sessions
/// of their own, so a save one of them lost never stands in the way of recording it.
/// </remarks>
public sealed class OutboxProcessor(
    OutboxSession outbox,
    FactDispatch dispatch,
    TimeProvider timeProvider,
    IOptions<OutboxOptions> options,
    ILogger<OutboxProcessor> logger)
{
    /// <summary>
    /// Claims and delivers messages one at a time, at most one batch of them. Answers how many
    /// were claimed, so the caller knows whether the table may hold more.
    /// </summary>
    /// <param name="claimant">Who is claiming — recorded on each row as provenance.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task<int> ProcessBatchAsync(string claimant, CancellationToken cancellationToken)
    {
        var batchSize = options.Value.BatchSize;
        var claimedCount = 0;

        while (claimedCount < batchSize)
        {
            var message = await ClaimNextAsync(claimant, cancellationToken);

            if (message is null)
            {
                break;
            }

            claimedCount++;
            await DeliverAsync(message, cancellationToken);

            // Nothing of this message outlives its delivery: a save that was refused must not be
            // sent again with the next one, and a message claimed a second time must be read
            // again rather than answered from the tracker.
            outbox.Context.ChangeTracker.Clear();
        }

        return claimedCount;
    }

    // One statement claims and reads: the row comes back already leased to this worker, and rows
    // another worker holds are skipped (READPAST), not waited on. Raw SQL because the claim is the
    // one query EF cannot say: UPDATE … OUTPUT with locking hints. The table is the session's own,
    // read from its model and delimited by the provider (ADR 0132); every value is a parameter.
    private async Task<OutboxMessage?> ClaimNextAsync(string claimant, CancellationToken cancellationToken)
    {
        var configured = options.Value;
        var now = timeProvider.GetUtcNow().UtcDateTime;

        var claimed = await outbox.Context.Set<OutboxMessage>()
            .FromSqlRaw(
                ClaimStatement(outbox.MessageTable),
                configured.MaxAttempts,
                now,
                now,
                claimant,
                now + configured.LeaseDuration)
            .ToListAsync(cancellationToken);

        return claimed.SingleOrDefault();
    }

    private async Task DeliverAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var configured = options.Value;

        // One delivery attempt, one root span of its own, linked to the trace that committed
        // the fact — never its child: this attempt may run minutes and retries later, and the
        // request that produced the fact has long answered (ADR 0097). Everything below,
        // consumer spans and the outcome's save included, nests under it.
        using var activity = OutboxTelemetry.StartDeliveryActivity($"Deliver {message.Name}", message.TraceParent);
        activity?.SetTag(OutboxTelemetry.FactNameTag, message.Name);

        var started = Stopwatch.GetTimestamp();
        Exception? failure = null;

        try
        {
            var fact = IntegrationEventSerializer.Deserialize(message.Name, message.Version, message.Payload);
            var alreadyDelivered = await DeliveredConsumersOfAsync(message, cancellationToken);
            var outcome = await DispatchUnderLeaseAsync(message, fact, alreadyDelivered, cancellationToken);

            // Each success is written to the ledger in the same save as the message's
            // outcome, so a retry re-runs only the consumers still owed (ADR 0034).
            foreach (var consumerName in outcome.Delivered)
            {
                outbox.Context.Set<OutboxMessageConsumer>().Add(new OutboxMessageConsumer(
                    message.Id,
                    consumerName,
                    timeProvider.GetUtcNow().UtcDateTime));
            }

            if (outcome.EveryConsumerSettled)
            {
                message.MarkProcessed(timeProvider.GetUtcNow().UtcDateTime);
            }
            else
            {
                failure = outcome.Failures.Count == 1
                    ? outcome.Failures[0].Exception
                    : new AggregateException(outcome.Failures.Select(consumer => consumer.Exception));

                RecordFailure(
                    message,
                    string.Join(Environment.NewLine, outcome.Failures
                        .Select(consumer => $"{consumer.ConsumerName}: {consumer.Exception}")),
                    configured);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // What reaches this catch never ran a consumer: a payload nobody can deserialize,
            // or consumers the container cannot build, fails before the dispatch loop starts,
            // so there is no outcome to split and the whole message fails, exactly as before ADR 0034. No
            // consumer span exists to carry the cause, so the delivery span does — the one
            // place this exception appears in the trace.
            activity?.AddException(exception);
            failure = exception;
            RecordFailure(message, exception.ToString(), configured);
        }

        // Saved per message rather than per batch: an outcome, once known, survives whatever
        // the next message does to this process.
        var recorded = await TryRecordOutcomeAsync(cancellationToken);
        var delivered = recorded && failure is null;

        // Said after the save, not before it: an attempt another worker's claim made void has
        // spent no budget and poisoned nothing.
        if (!recorded)
        {
            logger.LogWarning(
                "Outbox message {MessageId} ({Name} v{Version}) was claimed by another worker during its delivery; this attempt records nothing.",
                message.Id,
                message.Name,
                message.Version);
        }
        else if (failure is not null)
        {
            ReportFailure(message, failure, configured);
        }

        if (delivered)
        {
            activity?.SetTag(OutboxTelemetry.OutcomeTag, OutboxTelemetry.DeliveredOutcome);

            // The business half of the metrics: every fact, counted once under its wire name
            // at the moment its last consumer settled — which is why the counter lives here
            // and not in any handler (ADR 0096).
            OutboxTelemetry.FactsDelivered.Add(1, new KeyValuePair<string, object?>(OutboxTelemetry.FactNameTag, message.Name));
        }
        else
        {
            activity?.SetTag(OutboxTelemetry.OutcomeTag, OutboxTelemetry.FailedOutcome);
            activity?.SetStatus(
                ActivityStatusCode.Error,
                recorded ? "The attempt failed; the envelope records why." : "The claim was lost; nothing was recorded.");
        }

        OutboxTelemetry.DeliveryDuration.Record(
            Stopwatch.GetElapsedTime(started).TotalSeconds,
            new KeyValuePair<string, object?>(OutboxTelemetry.FactNameTag, message.Name),
            new KeyValuePair<string, object?>(OutboxTelemetry.OutcomeTag, delivered ? OutboxTelemetry.DeliveredOutcome : OutboxTelemetry.FailedOutcome));
    }

    // The consumers run while the lease is renewed beside them, on the outbox's session, which
    // they never touch. The renewal has stopped before the outcome is written on that session.
    private async Task<DispatchOutcome> DispatchUnderLeaseAsync(
        OutboxMessage message,
        IntegrationEvent fact,
        IReadOnlySet<string> alreadyDelivered,
        CancellationToken cancellationToken)
    {
        using var settled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var renewing = KeepLeaseAsync(message, settled.Token);

        try
        {
            return await dispatch(fact, alreadyDelivered, cancellationToken);
        }
        finally
        {
            await settled.CancelAsync();
            await renewing;
        }
    }

    // A third of the lease between renewals, so that two can fail before it lapses.
    private async Task KeepLeaseAsync(OutboxMessage message, CancellationToken settled)
    {
        var leaseDuration = options.Value.LeaseDuration;
        using var timer = new PeriodicTimer(leaseDuration / 3, timeProvider);

        try
        {
            while (await timer.WaitForNextTickAsync(settled))
            {
                message.RenewLease(timeProvider.GetUtcNow().UtcDateTime + leaseDuration);

                try
                {
                    // Not canceled by the delivery settling: a save cut short could commit the
                    // lease and leave this session believing it did not.
                    await outbox.Context.SaveChangesAsync(CancellationToken.None);
                }
                catch (DbUpdateConcurrencyException)
                {
                    // Another worker holds the message. The save of the outcome is refused for
                    // the same reason, and says so.
                    return;
                }
                catch (Exception exception)
                {
                    logger.LogWarning(
                        exception,
                        "Renewing the claim on outbox message {MessageId} failed; the next renewal tries again.",
                        message.Id);
                }
            }
        }
        catch (OperationCanceledException) when (settled.IsCancellationRequested)
        {
            // The delivery settled, or the host is stopping.
        }
    }

    // Answers false when another worker has claimed the message since. The envelope and the ledger
    // rows are one save, so a refused one writes neither.
    private async Task<bool> TryRecordOutcomeAsync(CancellationToken cancellationToken)
    {
        try
        {
            await outbox.Context.SaveChangesAsync(cancellationToken);

            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    // The claim over one outbox's envelope table. {0} is the attempt budget, {1} and {2} the
    // present instant, {3} the claimant and {4} the end of the lease, all sent as parameters; the
    // table alone is part of the text, and it comes from the model.
    private static string ClaimStatement(string messageTable) => $$"""
        WITH claimable AS (
            SELECT TOP (1) *
            FROM {{messageTable}} WITH (UPDLOCK, READPAST, ROWLOCK)
            WHERE ProcessedOnUtc IS NULL
              AND Attempts < {0}
              AND (ClaimedUntil IS NULL OR ClaimedUntil < {1})
              AND (NextAttemptOnUtc IS NULL OR NextAttemptOnUtc < {2})
            ORDER BY OccurredOnUtc, Id
        )
        UPDATE claimable
        SET ClaimedBy = {3}, ClaimedUntil = {4}
        OUTPUT inserted.*
        """;

    /// <summary>
    /// The ledger's answer for one message: which consumers it already reached. A message with no
    /// history skips the query — the ledger commits in the same save as the failure that would make
    /// a second attempt exist, so a row nothing has touched has no ledger rows.
    /// </summary>
    /// <remarks>
    /// The envelope answers whether it has a history, rather than this method reading its attempt
    /// counter. The counter was exact until an operator could put it back to zero, and a requeue
    /// does exactly that: asking it directly would skip the ledger for a message the ledger knows
    /// about, and re-run consumers that already succeeded (ADR 0034, ADR 0061).
    /// </remarks>
    private async Task<IReadOnlySet<string>> DeliveredConsumersOfAsync(
        OutboxMessage message,
        CancellationToken cancellationToken)
    {
        if (!message.MayHaveSettledConsumers)
        {
            return new HashSet<string>();
        }

        var delivered = await outbox.Context.Set<OutboxMessageConsumer>()
            .Where(delivery => delivery.MessageId == message.Id)
            .Select(delivery => delivery.ConsumerName)
            .ToListAsync(cancellationToken);

        return delivered.ToHashSet();
    }

    // The broad catches feeding this are the retry mechanism, not a shrug: whatever failed is
    // recorded on the envelope, the attempt is counted, and the message returns to the pool —
    // one doubling later — until the budget in MaxAttempts is spent.
    private void RecordFailure(OutboxMessage message, string error, OutboxOptions configured) =>
        message.RecordFailure(error, timeProvider.GetUtcNow().UtcDateTime, configured.RetryDelay);

    /// <summary>
    /// Says that a recorded attempt failed — Warning while the budget lasts, one Error at the
    /// moment the message poisons (ADR 0033).
    /// </summary>
    private void ReportFailure(OutboxMessage message, Exception exception, OutboxOptions configured)
    {
        if (message.Attempts >= configured.MaxAttempts)
        {
            // Counted at the same transition the log announces, and under the same fact name the
            // other outbox instruments use: this is the alarm's metric, where the health probe's
            // Degraded is its screen (ADR 0061, ADR 0096).
            OutboxTelemetry.Poisoned.Add(1, new KeyValuePair<string, object?>(OutboxTelemetry.FactNameTag, message.Name));

            // Error, once, at the transition: this is the moment the system gives up on a
            // committed fact. It was the whole of the dead-letter surface until ADR 0061, and is
            // still the only half that reaches a log aggregator rather than a screen.
            logger.LogError(
                exception,
                "Outbox message {MessageId} ({Name} v{Version}) is poison after {Attempts} attempts; it stays in the table for an operator.",
                message.Id,
                message.Name,
                message.Version,
                message.Attempts);
        }
        else
        {
            logger.LogWarning(
                "Delivering outbox message {MessageId} ({Name} v{Version}) failed on attempt {Attempts} of {MaxAttempts}; next try after {NextAttemptOnUtc:O}.",
                message.Id,
                message.Name,
                message.Version,
                message.Attempts,
                configured.MaxAttempts,
                message.NextAttemptOnUtc);
        }
    }

    /// <summary>
    /// Deletes messages delivered longer ago than the retention period. Answers how many rows
    /// went, so the caller can say so when the count is worth a sentence.
    /// </summary>
    /// <remarks>
    /// Only delivered rows are ever swept: a poison row is an operator's evidence and deleting it
    /// would be the mechanism destroying its own crime scene. The filtered index over delivered
    /// rows makes this a range seek that finds nothing almost every poll (ADR 0033).
    /// </remarks>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task<int> SweepDeliveredAsync(CancellationToken cancellationToken)
    {
        var boundary = timeProvider.GetUtcNow().UtcDateTime - options.Value.RetentionPeriod;

        var swept = await outbox.Context.Set<OutboxMessage>()
            .Where(message => message.ProcessedOnUtc != null && message.ProcessedOnUtc < boundary)
            .ExecuteDeleteAsync(cancellationToken);

        if (swept > 0)
        {
            logger.LogInformation(
                "Swept {Count} delivered outbox messages older than {RetentionPeriod}.",
                swept,
                options.Value.RetentionPeriod);
        }

        return swept;
    }
}
