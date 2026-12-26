using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Retention;

/// <summary>
/// Run at one UTC hour each day. Sheets, refusal motives, the enrollment count and ended warnings are separate
/// steps, and each chunk runs in its own scope. A chunk that fails is retried one row at a time, so
/// a row the store cannot read, or one that lost a row-version race with another host, waits for the
/// next pass alone while the rest of the review goes on.
/// </summary>
public sealed class ParticipantRetentionWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<ParticipantRetentionOptions> options,
    TimeProvider timeProvider,
    ILogger<ParticipantRetentionWorker> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        while (!stoppingToken.IsCancellationRequested)
        {
            var now = timeProvider.GetUtcNow();
            var next = new DateTimeOffset(now.Year, now.Month, now.Day, settings.HourUtc, 0, 0, TimeSpan.Zero);
            await Task.Delay((next > now ? next : next.AddDays(1)) - now, timeProvider, stoppingToken);

            var cutoff = timeProvider.GetUtcNow();
            await ReviewSheetsAsync(settings, cutoff, stoppingToken);
            await ReviewRefusalsAsync(settings, cutoff, stoppingToken);
            await CountEnrollmentsAsync(settings, cutoff, stoppingToken);

            // Before the unlinking, which keeps a removed answer once its warning has ended. The ended warning still
            // holds the instant of that removal.
            await EraseEndedWarningsAsync(settings, cutoff, stoppingToken);
            if (!settings.ReportOnly)
            {
                await UnlinkExpiredAsync(settings, cutoff, stoppingToken);
            }
        }
    }

    private async Task ReviewSheetsAsync(ParticipantRetentionOptions settings, DateTimeOffset cutoff, CancellationToken stoppingToken)
    {
        IReadOnlyList<AttendanceSheetId> ids = [];
        if (!await TryAsync("the sheet keys", 0, async batch => ids = await batch.SheetIdsAsync(stoppingToken), stoppingToken))
        {
            return;
        }

        int scanned = 0, due = 0, reminders = 0;
        var skipped = await ReviewInChunksAsync("a sheet", ids, settings.BatchSize, async (batch, chunk) =>
        {
            var counts = await batch.ProcessAsync(cutoff, settings, chunk, stoppingToken);
            scanned += counts.Scanned;
            due += counts.Due;
            reminders += counts.Reminders;
        }, stoppingToken);

        logger.LogInformation(
            "Participant retention reviewed {Sheets} sheets. Due sheets {DueSheets}, reminders {Reminders}, " +
            "report only {ReportOnly}, skipped sheets {SkippedSheets}.",
            scanned, due, reminders, settings.ReportOnly, skipped);
    }

    private async Task ReviewRefusalsAsync(ParticipantRetentionOptions settings, DateTimeOffset cutoff, CancellationToken stoppingToken)
    {
        IReadOnlyList<EnrollmentId> ids = [];
        if (!await TryAsync("the refusal keys", 0, async batch => ids = await batch.RefusalIdsAsync(stoppingToken), stoppingToken))
        {
            return;
        }

        int scanned = 0, due = 0;
        var skipped = await ReviewInChunksAsync("a refusal", ids, settings.BatchSize, async (batch, chunk) =>
        {
            var (chunkSize, chunkDue) = await batch.ProcessRefusalsAsync(cutoff, settings, chunk, stoppingToken);
            scanned += chunkSize;
            due += chunkDue;
        }, stoppingToken);

        logger.LogInformation(
            "Participant retention reviewed {Refusals} refusals. Due refusal motives {DueMotives}, " +
            "report only {ReportOnly}, skipped refusals {SkippedRefusals}.",
            scanned, due, settings.ReportOnly, skipped);
    }

    private async Task UnlinkExpiredAsync(ParticipantRetentionOptions settings, DateTimeOffset cutoff, CancellationToken stoppingToken)
    {
        // The step names predate the 31 days (ADR 0184) and stay as logged: these keys are the ones due
        // for unlinking, not every expired enrollment.
        IReadOnlyList<EnrollmentId> ids = [];
        if (await TryAsync("the expired enrollment keys", 0, async batch => ids = await batch.UnlinkingDueIdsAsync(cutoff, stoppingToken), stoppingToken))
        {
            await ReviewInChunksAsync("an expired enrollment", ids, settings.BatchSize,
                (batch, chunk) => batch.UnlinkExpiredAsync(cutoff, settings, chunk, stoppingToken), stoppingToken);
        }
    }

    // RET-07: a warning nobody counts any more is erased in every mode, and no hold keeps it (ADR 0225).
    private async Task EraseEndedWarningsAsync(ParticipantRetentionOptions settings, DateTimeOffset cutoff, CancellationToken stoppingToken)
    {
        IReadOnlyList<UserId> ids = [];
        if (!await TryAsync("the warned member keys", 0, async batch => ids = await batch.WarnedMemberIdsAsync(stoppingToken), stoppingToken))
        {
            return;
        }

        var erased = 0;
        var skipped = await ReviewInChunksAsync("a warned member", ids, settings.BatchSize, async (batch, chunk)
            => erased += await batch.EraseEndedWarningsAsync(cutoff, chunk, stoppingToken), stoppingToken);

        logger.LogInformation(
            "Participant retention reviewed the warnings of {WarnedMembers} members. Members with an ended warning or " +
            "suspension erased {ErasedWarnings}, skipped {SkippedWarnings}.",
            ids.Count, erased, skipped);
    }

    // RET-05: anonymous totals, never a breakdown. An enrollment with no known end has no deadline to
    // compare, so it is counted apart for review rather than guessed into any total. Among the retained,
    // those past the 31 days that still name their participant are counted before this pass unlinks
    // them: outside holds, how many cleanup unlinks now, or would unlink in report-only; under a hold,
    // how many it keeps linked.
    private async Task CountEnrollmentsAsync(ParticipantRetentionOptions settings, DateTimeOffset cutoff, CancellationToken stoppingToken)
    {
        int retained = 0, undated = 0;
        (int Due, int Held) unlinking = (0, 0);
        if (await TryAsync("the enrollment count", 0, async batch =>
            {
                retained = await batch.CountRetainedEnrollmentsAsync(cutoff, stoppingToken);
                unlinking = await batch.CountUnlinkingDueEnrollmentsAsync(cutoff, settings.HeldSessionIds, stoppingToken);
                undated = await batch.CountUndatedEnrollmentsAsync(stoppingToken);
            }, stoppingToken))
        {
            logger.LogInformation(
                "Participant retention counted {RetainedEnrollments} retained enrollments past operational expiry, " +
                "{UnlinkingDueEnrollments} of them still linked and due for unlinking, " +
                "{HeldUnlinkingDueEnrollments} more kept linked by a hold, " +
                "and {UndatedEnrollments} enrollments with no known end.",
                retained, unlinking.Due, unlinking.Held, undated);
        }
    }

    // The keys were read once, before the first chunk, so a row added meanwhile moves nothing. A chunk
    // that fails is retried one row at a time: only a row that fails on its own is skipped, and it is
    // reviewed again on the next pass. Answers how many rows were skipped.
    private async Task<int> ReviewInChunksAsync<TId>(
        string step, IReadOnlyList<TId> ids, int size, Func<ParticipantRetentionBatch, IReadOnlyList<TId>, Task> review,
        CancellationToken stoppingToken)
    {
        var skipped = 0;
        for (var start = 0; start < ids.Count; start += size)
        {
            stoppingToken.ThrowIfCancellationRequested();
            var chunk = ids.Skip(start).Take(size).ToList();
            if (chunk.Count > 1 && await AttemptAsync(batch => review(batch, chunk), stoppingToken) is null)
            {
                continue;
            }

            for (var index = 0; index < chunk.Count; index++)
            {
                stoppingToken.ThrowIfCancellationRequested();
                var row = chunk[index];
                if (!await TryAsync(step, start + index, batch => review(batch, [row]), stoppingToken))
                {
                    skipped++;
                }
            }
        }

        return skipped;
    }

    private async Task<bool> TryAsync(
        string step, int position, Func<ParticipantRetentionBatch, Task> work, CancellationToken stoppingToken)
    {
        var failure = await AttemptAsync(work, stoppingToken);
        if (failure is not null)
        {
            // Name the step, the position in this pass and the exception type, never an identifier or a
            // message: a storage exception can quote the document being read.
            logger.LogError("Participant retention skipped {Step} at position {Position} after {FailureType}.",
                step, position, failure);
        }

        return failure is null;
    }

    // The type name of what failed, or null on success. Each attempt gets a scope and a context of its own,
    // so nothing a failed attempt tracked can reach the next one. Only the host's own stop passes through:
    // any other cancellation is a query that ran out of time, a failure like the others.
    private async Task<string?> AttemptAsync(Func<ParticipantRetentionBatch, Task> work, CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await work(scope.ServiceProvider.GetRequiredService<ParticipantRetentionBatch>());
            return null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            return exception.GetType().Name;
        }
    }
}
