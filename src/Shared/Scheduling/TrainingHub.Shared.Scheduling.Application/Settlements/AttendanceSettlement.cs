using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Settlements;

/// <summary>
/// Presumes the days nobody attested and completes the sessions whose every day has an outcome,
/// once for both stacks (ADR 0145).
/// </summary>
/// <remarks>
/// <para>
/// Nobody asks for this: a day is presumable seven days after it ends, so a worker each host runs
/// calls it on a timer, on the model of the settlement of enrollments (ADR 0121). One pass reads the
/// clock once and does three things, each committed before the next asks what it needs. It presumes
/// the sheets a trainer opened and left without an outcome; it opens, and presumes, the sheet of
/// every other day of a published session that ended long enough ago; and it offers the outcomes
/// to the sessions every one of whose days has one, which decide whether they are completed.
/// </para>
/// <para>
/// Every sheet and session it reads leaves the set it was found in, so a batch never comes back.
/// Two hosts reading the same batch at once meet on the versions: one commits, the other fails its
/// save and finds nothing left to do at its next poll. The days of a canceled session that ended
/// before it was canceled had their sheet opened when it was canceled, so the first step finds them.
/// </para>
/// </remarks>
/// <param name="sessionRepository">Where the sessions are found and staged.</param>
/// <param name="enrollmentRepository">Where the enrollments that held a seat are found.</param>
/// <param name="sheetRepository">Where the sheets are found and staged.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
/// <param name="timeProvider">The clock, read once per pass (ADR 0113).</param>
public sealed class AttendanceSettlement(
    ITrainingSessionRepository sessionRepository,
    IEnrollmentRepository enrollmentRepository,
    IAttendanceSheetRepository sheetRepository,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Settles one batch of what is due, and commits it.
    /// </summary>
    /// <param name="batchSize">How many sheets, then how many sessions, at most, each step takes.</param>
    /// <param name="cancellationToken">A token to cancel the batch.</param>
    /// <returns>
    /// How many sheets and sessions were settled; fewer than the batch size, taken step by step,
    /// once nothing more is due.
    /// </returns>
    public async Task<int> SettleDueAsync(int batchSize, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var now = timeProvider.GetUtcNow();
        var endedBefore = now - AttendanceSheet.PresumptionDelay;

        var presumed = await PresumeTheOpenSheetsAsync(endedBefore, now, batchSize, cancellationToken);
        var opened = await PresumeTheDaysNobodyOpenedAsync(endedBefore, now, batchSize, cancellationToken);
        var completed = await CompleteTheSettledSessionsAsync(batchSize, cancellationToken);

        return Math.Max(presumed, Math.Max(opened, completed));
    }

    private async Task<int> PresumeTheOpenSheetsAsync(
        DateTimeOffset endedBefore,
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var sheets = await sheetRepository.GetWithoutOutcomeEndedBeforeAsync(endedBefore, batchSize, cancellationToken);

        foreach (var sheet in sheets)
        {
            sheet.PresumeGiven(now).Switch(
                () => sheetRepository.Update(sheet),
                errors => throw Refused("a sheet", errors));
        }

        await CommitAsync(sheets.Count, cancellationToken);

        return sheets.Count;
    }

    private async Task<int> PresumeTheDaysNobodyOpenedAsync(
        DateTimeOffset endedBefore,
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var sessions = await sessionRepository.GetWithDaysWithoutASheetEndedBeforeAsync(endedBefore, batchSize, cancellationToken);

        foreach (var session in sessions)
        {
            var enrollments = await enrollmentRepository.GetParticipantsBySessionAsync(session.Id, cancellationToken);
            var opened = (await sheetRepository.GetBySessionAsync(session.Id, cancellationToken))
                .Select(sheet => sheet.TrainingOccurrenceId)
                .ToHashSet();

            foreach (var occurrence in session.Occurrences.Where(day => day.Schedule.EndsAt <= endedBefore && !opened.Contains(day.Id)))
            {
                var sheet = AttendanceSheet.OpenToPresume(session, occurrence.Id, enrollments, now)
                    .Match(created => created, errors => throw Refused("a day", errors));

                sheet.PresumeGiven(now).Switch(
                    () => sheetRepository.Add(sheet),
                    errors => throw Refused("a sheet", errors));
            }
        }

        await CommitAsync(sessions.Count, cancellationToken);

        return sessions.Count;
    }

    private async Task<int> CompleteTheSettledSessionsAsync(int batchSize, CancellationToken cancellationToken)
    {
        var sessions = await sessionRepository.GetWithEveryDaySettledAsync(batchSize, cancellationToken);

        foreach (var session in sessions)
        {
            var settled = await sheetRepository.GetOccurrencesWithAnOutcomeAsync(
                [.. session.Occurrences.Select(occurrence => occurrence.Id)],
                cancellationToken);

            session.Complete(settled).Switch(
                () => sessionRepository.Update(session),
                errors => throw Refused("a session", errors));
        }

        await CommitAsync(sessions.Count, cancellationToken);

        return sessions.Count;
    }

    private async Task CommitAsync(int staged, CancellationToken cancellationToken)
    {
        if (staged > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    private static InvalidOperationException Refused(string what, TrainingHub.Shared.Common.Errors.IReadOnlyErrorCollection errors)
        => new($"{what} refused a decision the domain never refuses here: {string.Join(", ", errors.Select(error => error.ErrorCode))}.");
}
