using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Settlements;

/// <summary>
/// Presumes unattested occurrences given after seven days and completes published sessions
/// with an outcome for every occurrence (ADR 0145).
/// </summary>
/// <remarks>
/// Each pass reads the clock once and commits each step before the next. First it settles
/// overdue open sheets, including those opened on cancellation. It then opens missing sheets
/// for overdue occurrences of published sessions and records the presumption. Finally each
/// eligible session decides whether to complete, and its feedback survey opens in the same save
/// (ADR 0220). If two hosts compete, the version check rejects the stale write and the next poll
/// finds only work still due (ADR 0121).
/// </remarks>
/// <param name="sessionRepository">Where the sessions are found and staged.</param>
/// <param name="enrollmentRepository">Where the enrollments that held a seat are found.</param>
/// <param name="sheetRepository">Where the sheets are found and staged.</param>
/// <param name="surveyRepository">Where the survey of a completed session is staged.</param>
/// <param name="makeUpRepository">Where the guests of a class are found (ADR 0200).</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
/// <param name="timeProvider">The clock, read once per pass (ADR 0113).</param>
public sealed class AttendanceSettlement(
    ITrainingSessionRepository sessionRepository,
    IEnrollmentRepository enrollmentRepository,
    IAttendanceSheetRepository sheetRepository,
    IFeedbackSurveyRepository surveyRepository,
    IMakeUpRepository makeUpRepository,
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

        var due = await sessionRepository.GetWithDueReplacementsAsync(now, batchSize, cancellationToken);
        foreach (var session in due)
        {
            session.ExpireReplacements(now).Switch(
                () => sessionRepository.Update(session), errors => throw Refused("a replacement", errors));
        }

        await CommitAsync(due.Count, cancellationToken);
        var presumed = await PresumeTheOpenSheetsAsync(endedBefore, now, batchSize, cancellationToken);
        var opened = await PresumeOccurrencesWithoutSheetsAsync(endedBefore, now, batchSize, cancellationToken);
        var completed = await CompleteTheSettledSessionsAsync(now, batchSize, cancellationToken);

        return Math.Max(due.Count, Math.Max(presumed, Math.Max(opened, completed)));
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

    private async Task<int> PresumeOccurrencesWithoutSheetsAsync(
        DateTimeOffset endedBefore,
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var sessions = await sessionRepository.GetWithOverdueOccurrencesWithoutSheetsAsync(endedBefore, batchSize, cancellationToken);

        foreach (var session in sessions)
        {
            var enrollments = await enrollmentRepository.GetParticipantsBySessionAsync(session.Id, cancellationToken);
            var makeUps = await makeUpRepository.GetByHostSessionAsync(session.Id, cancellationToken);
            var opened = (await sheetRepository.GetBySessionAsync(session.Id, cancellationToken))
                .Select(sheet => sheet.TrainingOccurrenceId)
                .ToHashSet();

            foreach (var occurrence in session.Occurrences.Where(candidate =>
                         !candidate.NeedsReplacement && candidate.Schedule.EndsAt <= endedBefore && !opened.Contains(candidate.Id)))
            {
                var sheet = AttendanceSheet.OpenToPresume(session, occurrence.Id, enrollments, now, makeUps)
                    .Match(created => created, errors => throw Refused("an occurrence", errors));

                sheet.PresumeGiven(now).Switch(
                    () => sheetRepository.Add(sheet),
                    errors => throw Refused("a sheet", errors));
            }
        }

        await CommitAsync(sessions.Count, cancellationToken);

        return sessions.Count;
    }

    private async Task<int> CompleteTheSettledSessionsAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
    {
        var sessions = await sessionRepository.GetWithEveryOccurrenceSettledAsync(batchSize, cancellationToken);

        foreach (var session in sessions)
        {
            var settled = await sheetRepository.GetOccurrencesWithAnOutcomeAsync(
                [.. session.Occurrences.Select(occurrence => occurrence.Id)],
                cancellationToken);

            session.Complete(settled).Switch(
                () => sessionRepository.Update(session),
                errors => throw Refused("a session", errors));

            // In the save that completes the session, so the thank-you always finds the survey it invites to (ADR 0220).
            FeedbackSurvey.Open(session, now).Switch(surveyRepository.Add, errors => throw Refused("a survey", errors));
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
