using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>
/// One change a trainer makes to the attendance sheet of an occurrence of their own session, once for both
/// stacks (ADR 0145, ADR 0146).
/// </summary>
/// <remarks>
/// <para>
/// Only the session's trainer takes the sheet, and whose session it is is decided where it is for
/// every use case, by <see cref="OwnTrainingSessionChange.FindTeachingAsync"/> (ADR 0122): a session that
/// is somebody else's, an occurrence it does not have and a sheet nobody opened answer the same
/// not found, because to this caller they are the same thing.
/// </para>
/// <para>
/// Opening is idempotent, so a trainer who reloads the screen, or two hosts that race, meet the same
/// sheet. The other changes need it open, and write the sheet whole: a changed mark retains its
/// history, the outcome is written once and a second attempt is refused by the sheet.
/// </para>
/// </remarks>
public static class AttendanceChange
{
    private const string SheetChanged =
        "The attendance sheet was changed by another request since it was read. Read it again before changing it.";

    /// <summary>
    /// Opens the sheet of one occurrence of the caller's session, for the caller to take.
    /// </summary>
    /// <param name="trainingSessionRepository">Where the session is loaded.</param>
    /// <param name="enrollmentRepository">Where the participants of the session are loaded.</param>
    /// <param name="sheetRepository">Where the sheet is looked for and staged.</param>
    /// <param name="makeUpRepository">Where the guests of that class are found (ADR 0200).</param>
    /// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
    /// <param name="trainerId">The caller, who must be the session's trainer.</param>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="now">The present instant (ADR 0113).</param>
    /// <param name="cancellationToken">A token to cancel the change.</param>
    /// <returns>
    /// An existing sheet always succeeds for the owner. Missing sessions and occurrences yield
    /// <see cref="ErrorCodes.NotFound"/>. A trainer cannot open a new sheet after cancellation
    /// or before the occurrence starts.
    /// </returns>
    public static async Task<Result> OpenAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IEnrollmentRepository enrollmentRepository,
        IAttendanceSheetRepository sheetRepository,
        IMakeUpRepository makeUpRepository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enrollmentRepository);
        ArgumentNullException.ThrowIfNull(makeUpRepository);
        ArgumentNullException.ThrowIfNull(sheetRepository);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        var session = await OwnTrainingSessionChange.FindTeachingAsync(
            trainingSessionRepository, trainerId, trainingSessionId, trainingOccurrenceId, cancellationToken);
        var occurrenceId = TrainingOccurrenceId.Create(trainingOccurrenceId);

        var occurrence = session?.Occurrences.FirstOrDefault(candidate => candidate.Id == occurrenceId);
        if (session is null || occurrence is null)
        {
            return Result.Failure(ErrorCodes.NotFound, NotFound(trainingSessionId, trainingOccurrenceId));
        }

        if (await sheetRepository.GetByOccurrenceAsync(occurrenceId, cancellationToken) is not null)
        {
            return Result.Success();
        }

        // Only the cancellation transaction can open sheets for days that had begun (ATT-17).
        // A day canceled before it began still gets the domain's DayNotHeld refusal.
        if (session.Status == TrainingSessionStatus.Canceled
            && (session.Cancellation is null || occurrence.FirstStart <= session.Cancellation.CanceledAt))
        {
            return Result.Failure(TrainingSessionErrorCodes.Canceled,
                "A trainer cannot open a new attendance sheet after the session was canceled.");
        }

        var enrollments = await enrollmentRepository.GetParticipantsBySessionAsync(session.Id, cancellationToken);

        var makeUps = await makeUpRepository.GetByHostSessionAsync(session.Id, cancellationToken);

        return await AttendanceSheet.Open(session, occurrenceId, enrollments, now, makeUps).MatchAsync(
            async sheet =>
            {
                sheetRepository.Add(sheet);

                try
                {
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }
                catch (UniqueConstraintViolationException)
                {
                    // Another request opened the same sheet a moment earlier: it is open, which is
                    // what was asked for.
                }

                return Result.Success();
            },
            Result.FailureAsync);
    }

    /// <summary>
    /// Takes, or takes again, the mark of one participant on the caller's sheet.
    /// </summary>
    /// <param name="trainingSessionRepository">Where the session is loaded.</param>
    /// <param name="sheetRepository">Where the sheet is loaded and staged.</param>
    /// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
    /// <param name="trainerId">The caller, who must be the session's trainer.</param>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="enrollmentId">The enrollment the mark is about.</param>
    /// <param name="author">The signed-in account behind the trainer.</param>
    /// <param name="mark">The name of the mark.</param>
    /// <param name="now">The present instant (ADR 0113).</param>
    /// <param name="cancellationToken">A token to cancel the change.</param>
    /// <returns>
    /// Success; <see cref="ErrorCodes.NotFound"/> when the caller has no such open sheet;
    /// <see cref="ErrorCodes.ConcurrencyConflict"/> when another request changed it first; or what
    /// the sheet refused.
    /// </returns>
    public static Task<Result> RecordMarkAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IAttendanceSheetRepository sheetRepository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        Guid enrollmentId,
        UserId author,
        string mark,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
        => ChangeAsync(
            trainingSessionRepository,
            sheetRepository,
            unitOfWork,
            trainerId,
            trainingSessionId,
            trainingOccurrenceId,
            (sheet, _) => AttendanceMark.Take(mark).Match(
                taken => sheet.RecordMark(EnrollmentId.Create(enrollmentId), taken, author, now),
                Result.Failure),
            cancellationToken);

    /// <summary>
    /// Closes the caller's sheet, which attests that the occurrence was given.
    /// </summary>
    /// <param name="trainingSessionRepository">Where the session is loaded.</param>
    /// <param name="sheetRepository">Where the sheet is loaded and staged.</param>
    /// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
    /// <param name="trainerId">The caller, who must be the session's trainer.</param>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="now">The present instant (ADR 0113).</param>
    /// <param name="cancellationToken">A token to cancel the change.</param>
    /// <returns>The outcomes <see cref="RecordMarkAsync"/> describes.</returns>
    public static Task<Result> CloseAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IAttendanceSheetRepository sheetRepository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
        => ChangeAsync(
            trainingSessionRepository,
            sheetRepository,
            unitOfWork,
            trainerId,
            trainingSessionId,
            trainingOccurrenceId,
            (sheet, _) => sheet.Close(now),
            cancellationToken);

    /// <summary>
    /// Declares, on the caller's sheet, that the occurrence was not given.
    /// </summary>
    /// <param name="trainingSessionRepository">Where the session is loaded.</param>
    /// <param name="sheetRepository">Where the sheet is loaded and staged.</param>
    /// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
    /// <param name="trainerId">The caller, who must be the session's trainer.</param>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="cause">The name of the cause.</param>
    /// <param name="note">What the trainer wrote, blank for nothing.</param>
    /// <param name="now">The present instant (ADR 0113).</param>
    /// <param name="cancellationToken">A token to cancel the change.</param>
    /// <returns>The outcomes <see cref="RecordMarkAsync"/> describes.</returns>
    public static Task<Result> DeclareNotGivenAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IAttendanceSheetRepository sheetRepository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        string cause,
        string? note,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
        => ChangeAsync(
            trainingSessionRepository,
            sheetRepository,
            unitOfWork,
            trainerId,
            trainingSessionId,
            trainingOccurrenceId,
            (sheet, _) => NotGivenCause.Choose(cause).Match(
                chosen => string.IsNullOrWhiteSpace(note)
                    ? sheet.DeclareNotGiven(chosen, null, now)
                    : CancellationNote.Create(note).Match(
                        written => sheet.DeclareNotGiven(chosen, written, now),
                        Result.Failure),
                Result.Failure),
            cancellationToken);

    /// <summary>
    /// Finds the sheet of an occurrence of the caller's session, and only theirs.
    /// </summary>
    /// <param name="trainingSessionRepository">Where the session is loaded.</param>
    /// <param name="sheetRepository">Where the sheet is loaded.</param>
    /// <param name="trainerId">The caller, who must be the session's trainer.</param>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="cancellationToken">A token to cancel the lookup.</param>
    /// <returns>The sheet, or <see langword="null"/> when the caller has none for that occurrence.</returns>
    public static async Task<AttendanceSheet?> FindOwnAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IAttendanceSheetRepository sheetRepository,
        TrainerId trainerId,
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        CancellationToken cancellationToken = default)
        => (await FindOwnWithSessionAsync(trainingSessionRepository, sheetRepository, trainerId,
            trainingSessionId, trainingOccurrenceId, cancellationToken))?.Sheet;

    private static async Task<(AttendanceSheet Sheet, TrainingSession Session)?> FindOwnWithSessionAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IAttendanceSheetRepository sheetRepository,
        TrainerId trainerId,
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sheetRepository);

        var session = await OwnTrainingSessionChange.FindTeachingAsync(
            trainingSessionRepository, trainerId, trainingSessionId, trainingOccurrenceId, cancellationToken);

        if (session is null)
        {
            return null;
        }

        var sheet = await sheetRepository.GetByOccurrenceAsync(TrainingOccurrenceId.Create(trainingOccurrenceId), cancellationToken);

        return sheet is not null && sheet.TrainingSessionId == session.Id ? (sheet, session) : null;
    }

    /// <summary>
    /// The refusal for a sheet the caller has none of.
    /// </summary>
    /// <param name="trainingSessionId">The session asked for.</param>
    /// <param name="trainingOccurrenceId">The occurrence asked for.</param>
    /// <returns>The sentence.</returns>
    public static ErrorSentence NotFound(Guid trainingSessionId, Guid trainingOccurrenceId)
        => $"Attendance sheet of the occurrence `{trainingOccurrenceId}` of the training session `{trainingSessionId}` not found.";

    private static async Task<Result> ChangeAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IAttendanceSheetRepository sheetRepository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        Func<AttendanceSheet, TrainingSession, Result> change,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(change);

        var owned = await FindOwnWithSessionAsync(
            trainingSessionRepository, sheetRepository, trainerId, trainingSessionId, trainingOccurrenceId, cancellationToken);
        if (owned is not { } found)
        {
            return Result.Failure(ErrorCodes.NotFound, NotFound(trainingSessionId, trainingOccurrenceId));
        }

        var (sheet, session) = found;
        return await SaveAsync(sheetRepository, unitOfWork, sheet, change(sheet, session), cancellationToken);
    }

    internal static async Task<Result> SaveAsync(IAttendanceSheetRepository sheetRepository, ISchedulingUnitOfWork unitOfWork,
        AttendanceSheet sheet, Result changeResult, CancellationToken cancellationToken)
    {
        return await changeResult.MatchAsync(
            async () =>
            {
                sheetRepository.Update(sheet);

                try
                {
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }
                catch (ConcurrencyConflictException)
                {
                    // A request that changed the sheet between the read and this save wins.
                    return Result.Failure(ErrorCodes.ConcurrencyConflict, SheetChanged);
                }

                return Result.Success();
            },
            Result.FailureAsync);
    }

    /// <summary>Save the trainer's revision against the same sheet version as the attendance mark.</summary>
    public static Task<Result> EvaluateAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IAttendanceSheetRepository sheetRepository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        Guid enrollmentId,
        int score,
        string? comment,
        IReadOnlyList<string> motives,
        DateTimeOffset now,
        CancellationToken cancellationToken)
        => ChangeAsync(trainingSessionRepository, sheetRepository, unitOfWork, trainerId,
            trainingSessionId, trainingOccurrenceId,
            (sheet, session) => EvaluationScore.Create(score)
                .Match(
                    grade => OccurrenceEvaluation.Create(EnrollmentId.Create(enrollmentId), grade, comment, motives, now)
                        .Match(evaluation => sheet.Evaluate(evaluation, session.Status), Result.Failure),
                    scoreErrors =>
                    {
                        var errors = new ErrorCollection(scoreErrors);
                        errors.AddErrors(OccurrenceEvaluation.CheckFeedback(null, comment, motives));
                        return Result.Failure(errors);
                    }),
            cancellationToken);

    /// <summary>Record private words on a participant's line with the usual ownership and concurrency guards.</summary>
    public static Task<Result> RecordObservationAsync(
        ITrainingSessionRepository trainingSessionRepository, IAttendanceSheetRepository sheetRepository,
        ISchedulingUnitOfWork unitOfWork, TrainerId trainerId, Guid trainingSessionId,
        Guid trainingOccurrenceId, Guid enrollmentId, string text, DateTimeOffset now, CancellationToken cancellationToken)
        => ChangeAsync(trainingSessionRepository, sheetRepository, unitOfWork, trainerId,
            trainingSessionId, trainingOccurrenceId,
            (sheet, _) => AttendanceObservation.Create(text, now).Match(
                observation => sheet.RecordObservation(EnrollmentId.Create(enrollmentId), observation),
                Result.Failure),
            cancellationToken);

    /// <summary>Record teaching time for an interrupted occurrence on the caller's existing sheet.</summary>
    public static Task<Result> DeclareTaughtMinutesAsync(
        ITrainingSessionRepository trainingSessionRepository, IAttendanceSheetRepository sheetRepository,
        ISchedulingUnitOfWork unitOfWork, TrainerId trainerId, Guid trainingSessionId,
        Guid trainingOccurrenceId, int minutes, UserId author, DateTimeOffset now, CancellationToken cancellationToken)
        => ChangeAsync(trainingSessionRepository, sheetRepository, unitOfWork, trainerId,
            trainingSessionId, trainingOccurrenceId,
            (sheet, session) => TaughtMinutes.Create(minutes).Match(
                taught => sheet.DeclareTaughtMinutes(session, taught, author, now),
                Result.Failure),
            cancellationToken);

    /// <summary>Use the assigned trainer guard before validating or writing attendance evidence.</summary>
    public static Task<Result> RecordTimeAsync(ITrainingSessionRepository sessions, IAttendanceSheetRepository sheets,
        ISchedulingUnitOfWork unitOfWork, TrainerId trainer, Guid trainingSessionId, Guid trainingOccurrenceId,
        Guid enrollmentId, UserId author, AttendanceTimeRequest request, DateTimeOffset now, CancellationToken cancellationToken)
        => ChangeAsync(sessions, sheets, unitOfWork, trainer, trainingSessionId, trainingOccurrenceId,
            (sheet, _) => ApplyTime(sheet, enrollmentId, author, request, now, null), cancellationToken);

    internal static Result ApplyTime(AttendanceSheet sheet, Guid enrollmentId, UserId author,
        AttendanceTimeRequest request, DateTimeOffset now, CorrectAttendanceTimeRequest? correction)
    {
        var errors = new ErrorCollection();
        AttendanceCorrectionReason? reason = null;
        if (correction is not null)
        {
            AttendanceCorrectionReason.Create(correction.Reason).Switch(value => reason = value, errors.AddErrors);
        }

        var visits = ReadIntervals(request.Visits, errors);
        var breaks = request.Breaks is null ? null : ReadIntervals(request.Breaks, errors);
        AttendanceTime? time = null;
        AttendanceTime.Create(sheet.Schedule, visits, breaks, request.ActualEnd, author, now, reason)
            .Switch(value => time = value, errors.AddErrors);
        return errors.Match(() => sheet.RecordTime(EnrollmentId.Create(enrollmentId), time!, request.ExpectedRevision, now),
            Result.Failure);
    }

    private static List<AttendanceInterval> ReadIntervals(List<AttendanceIntervalRequest> intervals, ErrorCollection errors)
    {
        var values = new List<AttendanceInterval>();
        foreach (var interval in intervals)
        {
            AttendanceInterval.Create(interval?.From, interval?.Until).Switch(values.Add, errors.AddErrors);
        }

        return values;
    }
}
