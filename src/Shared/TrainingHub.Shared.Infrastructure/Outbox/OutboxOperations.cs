using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Application.Dtos.Outbox;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Application.Outbox;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;

namespace TrainingHub.Shared.Infrastructure.Outbox;

/// <inheritdoc />
/// <remarks>
/// One surface over every outbox the host maps: each bounded context stages its facts in an outbox
/// of its own (ADR 0132), and an operator answers for the host, not for a schema. The contract an
/// operator reads is the one ADR 0061 published, unchanged: a list in delivery order, a requeue by
/// identifier. Which table a message sits in is this adapter's secret.
/// </remarks>
public sealed class OutboxOperations(
    IEnumerable<OutboxSession> outboxes,
    TimeProvider timeProvider,
    IOptions<OutboxOptions> options,
    ILogger<OutboxOperations> logger) : IOutboxOperations
{
    private readonly IReadOnlyList<OutboxSession> _outboxes = [.. outboxes];

    /// <inheritdoc />
    /// <remarks>
    /// The predicate is the claim query's own exclusion, read the other way round: the worker takes
    /// rows with <c>Attempts &lt; MaxAttempts</c>, so what it will never take again is exactly this.
    /// The budget is read from the same options the worker reads, because a poison row is defined by
    /// a configured number and not by a constant somebody copied.
    /// <para>
    /// Several outboxes make one list. Each is asked for the rows up to the end of the requested
    /// page in the shared total order, oldest fact first and the identifier settling the ties
    /// (ADR 0029); the page is then cut from their merge, so it is exactly the page one table
    /// holding every row would answer. The prefix grows with the page number, which suits a list an
    /// operator reads from the top and keeps short by acting on it.
    /// </para>
    /// <para>
    /// The ledger is asked afterwards, per outbox, about that outbox's rows on the page: an
    /// <c>IN</c> over at most one page of identifiers, instead of a query per row. The projection
    /// names the columns the DTO needs — the payload column, which this surface does not publish, is
    /// never read.
    /// </para>
    /// </remarks>
    public async Task<PagedResult<PoisonedMessageDto>> GetPoisonedAsync(
        PageRequest paging,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paging);

        var budget = options.Value.MaxAttempts;
        var prefix = (int)Math.Min((long)paging.Offset + paging.PageSize, int.MaxValue);
        var totalCount = 0;
        var candidates = new List<(OutboxSession Outbox, PoisonedMessageRow Row)>();

        foreach (var outbox in _outboxes)
        {
            var poisoned = outbox.Context.Set<OutboxMessage>()
                .AsNoTracking()
                .Where(message => message.ProcessedOnUtc == null && message.Attempts >= budget);

            totalCount += await poisoned.CountAsync(cancellationToken);

            var rows = await poisoned
                .OrderBy(message => message.OccurredOnUtc)
                .ThenBy(message => message.Id)
                .Take(prefix)
                .Select(message => new PoisonedMessageRow(
                    message.Id,
                    message.Name,
                    message.Version,
                    message.OccurredOnUtc,
                    message.Attempts,
                    message.Error,
                    message.RequeuedOnUtc))
                .ToListAsync(cancellationToken);

            candidates.AddRange(rows.Select(row => (outbox, row)));
        }

        var page = candidates
            .OrderBy(candidate => candidate.Row.OccurredOnUtc)
            .ThenBy(candidate => candidate.Row.Id)
            .Skip(paging.Offset)
            .Take(paging.PageSize)
            .ToList();

        var byMessage = new Dictionary<Guid, IReadOnlyList<string>>();

        foreach (var group in page.GroupBy(candidate => candidate.Outbox, candidate => candidate.Row.Id))
        {
            var identifiers = group.ToList();

            var settled = await group.Key.Context.Set<OutboxMessageConsumer>()
                .AsNoTracking()
                .Where(delivery => identifiers.Contains(delivery.MessageId))
                .Select(delivery => new { delivery.MessageId, delivery.ConsumerName })
                .ToListAsync(cancellationToken);

            foreach (var delivered in settled.GroupBy(delivery => delivery.MessageId))
            {
                byMessage[delivered.Key] =
                    [.. delivered.Select(delivery => delivery.ConsumerName).Order(StringComparer.Ordinal)];
            }
        }

        var described = page
            .Select(candidate => new PoisonedMessageDto
            {
                Id = candidate.Row.Id,
                Name = candidate.Row.Name,
                Version = candidate.Row.Version,
                OccurredOnUtc = candidate.Row.OccurredOnUtc,
                Attempts = candidate.Row.Attempts,
                Error = candidate.Row.Error,
                RequeuedOnUtc = candidate.Row.RequeuedOnUtc,
                DeliveredConsumers = byMessage.TryGetValue(candidate.Row.Id, out var consumers) ? consumers : []
            })
            .ToList();

        return new PagedResult<PoisonedMessageDto>(described, paging.Page, paging.PageSize, totalCount);
    }

    /// <summary>
    /// The columns one poison row contributes, before the ledger is asked what it already reached.
    /// </summary>
    /// <remarks>
    /// A shape that exists for the length of one method, so the projection EF translates names
    /// exactly the columns it reads and the DTO is never built half-empty. Private, because nothing
    /// outside this adapter has a reason to know the read happens in two statements.
    /// </remarks>
    private sealed record PoisonedMessageRow(
        Guid Id,
        string Name,
        int Version,
        DateTime OccurredOnUtc,
        int Attempts,
        string? Error,
        DateTime? RequeuedOnUtc);

    /// <inheritdoc />
    /// <remarks>
    /// Tracked, not an <c>ExecuteUpdate</c>: the transition belongs to the envelope, which is where
    /// the invariant that a requeue keeps its history lives. A set-based update would write the same
    /// columns while stepping around the one type that knows what they mean together.
    /// <para>
    /// The ledger is not touched, and that is the operation's whole safety. Its rows are what let
    /// the retry skip the consumers that already succeeded, so a requeue is idempotent in the way
    /// that matters: pressing it twice does not send a welcome email twice (ADR 0034).
    /// </para>
    /// <para>
    /// The identifier is looked for in each outbox in turn. A version-7 GUID minted by the
    /// publisher, it names one envelope in one table, so the first outbox that holds it is the only
    /// one (ADR 0132).
    /// </para>
    /// </remarks>
    public async Task<Result> RequeueAsync(Guid messageId, CancellationToken cancellationToken = default)
    {
        foreach (var outbox in _outboxes)
        {
            var message = await outbox.Context.Set<OutboxMessage>()
                .FirstOrDefaultAsync(candidate => candidate.Id == messageId, cancellationToken);

            if (message is not null)
            {
                return await RequeueAsync(outbox, message, cancellationToken);
            }
        }

        return Result.Failure(ErrorCodes.NotFound, $"No outbox message with identifier '{messageId}' exists.");
    }

    private async Task<Result> RequeueAsync(
        OutboxSession outbox,
        OutboxMessage message,
        CancellationToken cancellationToken)
    {
        if (message.ProcessedOnUtc is not null || message.Attempts < options.Value.MaxAttempts)
        {
            return Result.Failure(
                OutboxErrorCodes.NotPoison,
                message.ProcessedOnUtc is not null
                    ? "The message was delivered and cannot be requeued."
                    : "The message still has attempts left and is already scheduled for another try.");
        }

        // Read before the transition, which is the point of the line: after it, the counter is
        // zero and the number an operator wants to see in the log is gone.
        var spent = message.Attempts;

        message.Requeue(timeProvider.GetUtcNow().UtcDateTime);

        await outbox.Context.SaveChangesAsync(cancellationToken);

        // Information, and said here rather than left to the worker: the retry logs only if it
        // fails again, so without this line the only record of the decision would be the row.
        logger.LogInformation(
            "Outbox message {MessageId} ({Name} v{Version}) was requeued after {Attempts} failed attempts.",
            message.Id,
            message.Name,
            message.Version,
            spent);

        return Result.Success();
    }
}
