using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;

/// <summary>
/// The attendance marks and outcome for one day of a session (ADRs 0145 and 0162).
/// </summary>
/// <remarks>
/// <para>
/// Each occurrence has at most one sheet. This aggregate lists the enrollments that held a seat
/// that day, each with the seat held and one mark. The trainer records the initial mark. An
/// administrator can correct it with a private reason (ADR 0146).
/// </para>
/// <para>
/// The trainer may open the sheet once the day starts. Cancellation opens missing sheets for
/// days that began and records interruptions for days cut short. The settlement worker can open
/// a sheet to presume a day given. The outcome is recorded once and never changes.
/// </para>
/// </remarks>
public sealed class AttendanceSheet : AggregateRoot<AttendanceSheetId>
{
    /// <summary>
    /// How long after a day ends a day nobody attested is presumed given (ADR 0145).
    /// </summary>
    public static readonly TimeSpan PresumptionDelay = TimeSpan.FromDays(7);

    private readonly List<OccurrenceEvaluation> _evaluations = [];

    /// <summary>Every submitted revision, in write order, including superseded grades.</summary>
    public IReadOnlyList<OccurrenceEvaluation> Evaluations => _evaluations.AsReadOnly();

    /// <summary>The exclusive deadline follows the current schedule, independently of completion.</summary>
    public DateTimeOffset EvaluationDeadline => Schedule.EndsAt + OccurrenceEvaluation.GracePeriod;

    private readonly List<AttendanceEntry> _entries = [];

    /// <summary>
    /// The session whose day this is.
    /// </summary>
    public TrainingSessionId TrainingSessionId { get; private set; }

    /// <summary>
    /// The occurrence the sheet is about.
    /// </summary>
    public TrainingOccurrenceId TrainingOccurrenceId { get; private set; }

    /// <summary>
    /// The session's trainer, who alone takes the sheet.
    /// </summary>
    public TrainerId TrainerId { get; private set; }

    /// <summary>
    /// When the occurrence took place, as planned when the sheet was opened.
    /// </summary>
    public OccurrenceSchedule Schedule { get; private set; } = null!;

    /// <summary>
    /// The enrollments that held a seat that day, with the mark of each.
    /// </summary>
    public IReadOnlyCollection<AttendanceEntry> Entries => _entries.AsReadOnly();

    /// <summary>
    /// What became of the day, or <see langword="null"/> while nobody has said.
    /// </summary>
    public DayOutcome? Outcome { get; private set; }

    private AttendanceSheet(
        AttendanceSheetId id,
        TrainingSessionId trainingSessionId,
        TrainingOccurrenceId trainingOccurrenceId,
        TrainerId trainerId)
        : base(id)
    {
        TrainingSessionId = trainingSessionId;
        TrainingOccurrenceId = trainingOccurrenceId;
        TrainerId = trainerId;
    }

    /// <summary>
    /// Opens the sheet of an occurrence that has started, for its trainer to take.
    /// </summary>
    /// <param name="session">The session the occurrence belongs to.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="enrollments">The enrollments of the session, whatever became of them.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// The sheet, or a refusal when the occurrence is not the session's, the session was not held
    /// that day, or the occurrence has not started.
    /// </returns>
    public static Result<AttendanceSheet> Open(
        TrainingSession session,
        TrainingOccurrenceId trainingOccurrenceId,
        IReadOnlyCollection<Enrollment> enrollments,
        DateTimeOffset now)
        => Build(session, trainingOccurrenceId, enrollments)
            .Bind(sheet => sheet.Schedule.StartsAt <= now || sheet.Outcome?.Kind == DayOutcome.InterruptedName
                ? Result<AttendanceSheet>.Success(sheet)
                : Result<AttendanceSheet>.Failure(AttendanceSheetErrorCodes.NotStarted,
                    "This occurrence has not started: its sheet is not opened and no mark is taken before."));

    /// <summary>
    /// Opens, after the fact, the sheet of a day nobody attested, for the worker that presumes it.
    /// </summary>
    /// <remarks>
    /// Only a day that ended <see cref="PresumptionDelay"/> ago is opened this way. The sheet comes
    /// with every mark <see cref="AttendanceMark.NotRecorded"/> and no outcome: the worker records
    /// the presumption through <see cref="PresumeGiven"/>.
    /// </remarks>
    /// <param name="session">The session the occurrence belongs to.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="enrollments">The enrollments of the session, whatever became of them.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>The sheet, or a refusal when the day is not yet presumable or was not held.</returns>
    public static Result<AttendanceSheet> OpenToPresume(
        TrainingSession session,
        TrainingOccurrenceId trainingOccurrenceId,
        IReadOnlyCollection<Enrollment> enrollments,
        DateTimeOffset now)
        => Build(session, trainingOccurrenceId, enrollments)
            .Bind(sheet => sheet.EnsureNoOutcome().Bind(() => sheet.EnsurePresumable(now)).Match(
                () => Result<AttendanceSheet>.Success(sheet),
                Result<AttendanceSheet>.Failure));

    /// <summary>Exclusive deadline for the trainer's marks, corrections and private observations.</summary>
    public DateTimeOffset RecordingClosesAt => Schedule.EndsAt + AttendanceMark.RecordingPeriod;

    /// <summary>Record a first mark or retain both marks and the caller on a correction.</summary>
    public Result RecordMark(EnrollmentId enrollmentId, AttendanceMark mark, UserId author, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(mark);
        ArgumentNullException.ThrowIfNull(author);
        return ChangeEntry(enrollmentId, now, entry => entry.WithMark(mark, author, now));
    }

    /// <summary>Remove expired personal records while preserving the occurrence's delivery outcome.</summary>
    public Result RemoveExpiredData(DateTimeOffset now)
    {
        if (!ParticipantRetention.EvaluationExpired(Schedule.EndsAt, Outcome, now))
        {
            return Result.Success();
        }

        _evaluations.Clear();
        if (Outcome is { Note: not null, Cause: { } cause } outcome)
        {
            Outcome = DayOutcome.NotGiven(cause, null, outcome.RecordedAt);
        }

        if (ParticipantRetention.AttendanceExpired(Schedule.EndsAt, Outcome, now))
        {
            _entries.Clear();
        }
        else
        {
            for (var index = 0; index < _entries.Count; index++)
            {
                _entries[index] = _entries[index].WithoutObservations();
            }
        }

        return Result.Success();
    }

    /// <summary>Correct an existing mark after checking the version the administrator reviewed.</summary>
    public Result CorrectMarkByAdministrator(EnrollmentId enrollmentId, AttendanceMark expectedMark,
        AttendanceMark mark, AttendanceCorrectionReason reason, UserId administratorId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(enrollmentId);
        ArgumentNullException.ThrowIfNull(expectedMark);
        ArgumentNullException.ThrowIfNull(mark);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(administratorId);

        var index = _entries.FindIndex(entry => entry.EnrollmentId == enrollmentId);
        if (index < 0)
        {
            return Result.Failure(ErrorCodes.NotFound, "This enrollment has no attendance entry.");
        }

        if (!AttendanceMark.CanCorrectAsAdministrator(Schedule, Outcome, now))
        {
            return Schedule.StartsAt > now
                ? Result.Failure(AttendanceSheetErrorCodes.NotStarted, "This occurrence has not started.")
                : Result.Failure(AttendanceSheetErrorCodes.RecordingClosed, "Attendance recording is closed for this occurrence.");
        }

        var entry = _entries[index];
        if (entry.Mark != AttendanceMark.NotRecorded && entry.Mark != expectedMark)
        {
            return Result.Failure(ErrorCodes.ConcurrencyConflict, "The attendance mark changed. Read it again before correcting it.");
        }

        return ReplaceEntry(index, entry.WithCorrection(mark, administratorId, now, reason));
    }

    /// <summary>Append a private observation even for an absence, without assigning a score.</summary>
    public Result RecordObservation(EnrollmentId enrollmentId, string text, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(text);
        return ChangeEntry(enrollmentId, now, entry => entry.WithObservation(text, now));
    }

    private Result ChangeEntry(EnrollmentId enrollmentId, DateTimeOffset now,
        Func<AttendanceEntry, Result<AttendanceEntry>> change)
    {
        ArgumentNullException.ThrowIfNull(enrollmentId);

        if (Schedule.StartsAt > now)
        {
            return Result.Failure(AttendanceSheetErrorCodes.NotStarted, "This occurrence has not started: its sheet is not opened and no mark is taken before.");
        }

        if (!AttendanceMark.CanRecord(Schedule, Outcome, now))
        {
            return Result.Failure(AttendanceSheetErrorCodes.RecordingClosed, "Attendance recording is closed for this occurrence.");
        }

        var index = _entries.FindIndex(entry => entry.EnrollmentId == enrollmentId);
        if (index < 0)
        {
            return Result.Failure(AttendanceSheetErrorCodes.UnknownParticipant, "This enrollment held no seat on that day.");
        }

        return ReplaceEntry(index, change(_entries[index]));
    }

    private Result ReplaceEntry(int index, Result<AttendanceEntry> entryResult)
    {
        return entryResult.Match(
            updated =>
            {
                _entries[index] = updated;
                return Result.Success();
            },
            Result.Failure);
    }

    /// <summary>Record or revise the assessment of one attendee without changing the day's outcome.</summary>
    public Result Evaluate(EnrollmentId enrollmentId, int score, string? comment, IReadOnlyCollection<string> motives,
        TrainingSessionStatus status, DateTimeOffset now)
    {
        if (!OccurrenceEvaluation.IsOpenAt(status, Schedule, now))
        {
            return Result.Failure(AttendanceSheetErrorCodes.EvaluationClosed, "Evaluation is closed for this occurrence.");
        }

        var entry = _entries.Find(candidate => candidate.EnrollmentId == enrollmentId);
        if (entry is null || !OccurrenceEvaluation.Accepts(entry.Mark, Outcome))
        {
            return Result.Failure(AttendanceSheetErrorCodes.AttendanceRequired, "Record attendance before grading.");
        }

        return OccurrenceEvaluation.Create(enrollmentId, score, comment, motives, now).Match(
            revision =>
            {
                var previous = _evaluations.FindLast(item => item.EnrollmentId == enrollmentId);
                if (previous is null || previous.Score != revision.Score || previous.Comment != revision.Comment
                    || !previous.Motives.SequenceEqual(revision.Motives))
                {
                    _evaluations.Add(revision);
                }

                return Result.Success();
            },
            Result.Failure);
    }

    /// <summary>
    /// Closes the sheet, which attests that the day was given.
    /// </summary>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal when the day has not ended or already has its outcome.</returns>
    public Result Close(DateTimeOffset now)
        => EnsureItCanBeSettled(now).Tap(() => Outcome = DayOutcome.Given(now));

    /// <summary>
    /// Declares that the day was not given.
    /// </summary>
    /// <param name="cause">Why.</param>
    /// <param name="note">What the trainer wrote, which stays confidential.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal when the day has not ended or already has its outcome.</returns>
    public Result DeclareNotGiven(NotGivenCause cause, CancellationNote? note, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(cause);

        return EnsureItCanBeSettled(now).Tap(() => Outcome = DayOutcome.NotGiven(cause, note, now));
    }

    /// <summary>
    /// Follows its day to the schedule a reschedule gave it.
    /// </summary>
    /// <remarks>
    /// A day under way can still be moved for an unforeseen reason after its sheet was opened, so the
    /// sheet keeps the schedule of its day rather than the one it was opened with: closing and the
    /// presumption are judged on the day's new end. The marks already taken stay, and the trainer
    /// corrects them at the new sitting if they need to (ADR 0150). A day that has its outcome is
    /// over, and a day that is over is never moved, so the refusal only guards that rule.
    /// </remarks>
    /// <param name="schedule">The day's new schedule.</param>
    /// <returns>Success, or a refusal when the day already has its outcome.</returns>
    public Result Reschedule(OccurrenceSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        return EnsureNoOutcome().Tap(() => Schedule = schedule);
    }

    /// <summary>
    /// Presumes the day given, because nobody attested it within <see cref="PresumptionDelay"/>.
    /// </summary>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal when the delay has not passed or the day already has its outcome.</returns>
    public Result PresumeGiven(DateTimeOffset now)
        => EnsureNoOutcome().Bind(() => EnsurePresumable(now)).Tap(() => Outcome = DayOutcome.PresumedGiven(now));

    /// <summary>
    /// Records a cancellation during this occurrence. The entries and their marks stay intact.
    /// </summary>
    /// <param name="session">The canceled session whose day this sheet records.</param>
    /// <returns>Success, or a refusal for another day, a day outside the cancellation or a final outcome.</returns>
    public Result Interrupt(TrainingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var day = session.Occurrences.FirstOrDefault(candidate => candidate.Id == TrainingOccurrenceId);
        if (session.Id != TrainingSessionId || day is null)
        {
            return Result.Failure(AttendanceSheetErrorCodes.UnknownOccurrence, "This sheet belongs to another occurrence.");
        }

        if (session.Cancellation is not { } cancellation
            || cancellation.CanceledAt < day.FirstStart || cancellation.CanceledAt >= day.Schedule.EndsAt)
        {
            return Result.Failure(AttendanceSheetErrorCodes.NotInterrupted, "This day was not interrupted by a cancellation.");
        }

        return EnsureNoOutcome().Tap(() => Outcome = DayOutcome.Interrupted(cancellation.CanceledAt));
    }

    private static Result<AttendanceSheet> Build(
        TrainingSession session,
        TrainingOccurrenceId trainingOccurrenceId,
        IReadOnlyCollection<Enrollment> enrollments)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(trainingOccurrenceId);
        ArgumentNullException.ThrowIfNull(enrollments);

        var occurrence = session.Occurrences.FirstOrDefault(candidate => candidate.Id == trainingOccurrenceId);

        if (occurrence is null)
        {
            return Result<AttendanceSheet>.Failure(AttendanceSheetErrorCodes.UnknownOccurrence, "This session has no such occurrence.");
        }

        var schedule = occurrence.Schedule;

        if (!WasHeld(session, occurrence))
        {
            return Result<AttendanceSheet>.Failure(AttendanceSheetErrorCodes.DayNotHeld,
                "This session was not held that day: it is not published, or it was canceled before the day began.");
        }

        var sheet = new AttendanceSheet(AttendanceSheetId.Generate(), session.Id, trainingOccurrenceId, session.TrainerId)
        {
            Schedule = schedule,
        };

        foreach (var enrollment in enrollments.Where(candidate => candidate.TrainingSessionId == session.Id && HeldASeat(candidate, occurrence)))
        {
            sheet._entries.Add(AttendanceEntry.Begin(enrollment.Id, enrollment.SeatOn(trainingOccurrenceId)));
        }

        if (session.Cancellation is { } cancellation && cancellation.CanceledAt < schedule.EndsAt)
        {
            return sheet.Interrupt(session).Match(
                () => Result<AttendanceSheet>.Success(sheet),
                Result<AttendanceSheet>.Failure);
        }

        return Result<AttendanceSheet>.Success(sheet);
    }

    private static bool WasHeld(TrainingSession session, TrainingOccurrence occurrence)
        => session.Status == TrainingSessionStatus.Published
           || session.Status == TrainingSessionStatus.Completed
           || (session.Status == TrainingSessionStatus.Canceled && occurrence.FirstStart <= session.Cancellation!.CanceledAt);

    private static bool HeldASeat(Enrollment enrollment, TrainingOccurrence occurrence)
        => enrollment.Status == EnrollmentStatus.Confirmed
           || (enrollment.Status == EnrollmentStatus.Canceled && enrollment.CanceledAt >= occurrence.FirstStart);

    private Result EnsureItCanBeSettled(DateTimeOffset now)
        => EnsureNoOutcome().Bind(() => Schedule.EndsAt <= now
            ? Result.Success()
            : Result.Failure(AttendanceSheetErrorCodes.NotOver, "This occurrence has not ended: its sheet cannot be closed before."));

    private Result EnsureNoOutcome()
        => Outcome is null
            ? Result.Success()
            : Result.Failure(AttendanceSheetErrorCodes.AlreadyHasOutcome, "This day already has its outcome, which never changes.");

    private Result EnsurePresumable(DateTimeOffset now)
        => Schedule.EndsAt + PresumptionDelay <= now
            ? Result.Success()
            : Result.Failure(AttendanceSheetErrorCodes.NotYetPresumable,
                "A day nobody attested is presumed given seven days after it ends.");
}
