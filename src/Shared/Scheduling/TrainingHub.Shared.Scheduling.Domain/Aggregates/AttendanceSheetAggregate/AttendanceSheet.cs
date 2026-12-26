using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.Specifications;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;

/// <summary>
/// The attendance marks and outcome for one occurrence (ADRs 0145 and 0162).
/// </summary>
/// <remarks>
/// <para>
/// Each occurrence has at most one sheet, even when two share a date. Each entry lists
/// the enrollment, the seat held for this occurrence and one mark. The trainer records the initial mark. An
/// administrator can correct it with a private reason (ADR 0146).
/// </para>
/// <para>
/// The trainer may open the sheet once the occurrence starts. Cancellation opens missing sheets for
/// occurrences that began and records interruptions for occurrences cut short. The settlement worker can open
/// a sheet to presume an occurrence given. The outcome is recorded once and never changes.
/// </para>
/// </remarks>
public sealed class AttendanceSheet : AggregateRoot<AttendanceSheetId>
{
    /// <summary>
    /// How long after an occurrence ends it is presumed given if nobody attested it (ADR 0145).
    /// </summary>
    public static readonly TimeSpan PresumptionDelay = TimeSpan.FromDays(7);

    private readonly List<OccurrenceEvaluation> _evaluations = [];

    /// <summary>Every submitted revision, in write order, including superseded grades.</summary>
    public IReadOnlyList<OccurrenceEvaluation> Evaluations => _evaluations.AsReadOnly();

    /// <summary>The exclusive deadline follows the current schedule, independently of completion.</summary>
    public DateTimeOffset EvaluationDeadline => Schedule.EndsAt + OccurrenceEvaluation.GracePeriod;

    private readonly List<AttendanceReview> _reviews = [];

    /// <summary>Requests and appeals in submission order, including decisions.</summary>
    public IReadOnlyList<AttendanceReview> Reviews => _reviews.AsReadOnly();

    private readonly List<AttendanceEntry> _entries = [];

    /// <summary>
    /// The session whose occurrence this is.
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
    /// The current schedule, including any move after the sheet was opened.
    /// </summary>
    public OccurrenceSchedule Schedule { get; private set; } = null!;

    /// <summary>
    /// The enrollments expected at that occurrence, with the mark of each. A participant on break keeps
    /// their seat and has no entry (ADR 0199). A participant of another session who makes up a class
    /// there has one, as a guest (ADR 0200).
    /// </summary>
    public IReadOnlyCollection<AttendanceEntry> Entries => _entries.AsReadOnly();

    /// <summary>
    /// What became of the occurrence, or <see langword="null"/> while nobody has said.
    /// </summary>
    public OccurrenceOutcome? Outcome { get; private set; }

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
    /// <param name="makeUps">The make-ups hosted by the session, whose bookings for that occurrence join its roster (ADR 0200).</param>
    /// <returns>
    /// The sheet, or a refusal if the occurrence belongs to another session, was not held,
    /// or has not started.
    /// </returns>
    public static Result<AttendanceSheet> Open(
        TrainingSession session,
        TrainingOccurrenceId trainingOccurrenceId,
        IReadOnlyCollection<Enrollment> enrollments,
        DateTimeOffset now,
        IReadOnlyCollection<MakeUp>? makeUps = null)
        => Build(session, trainingOccurrenceId, enrollments, makeUps ?? [])
            .Bind(sheet => sheet.Schedule.StartsAt <= now || sheet.Outcome?.Kind == OccurrenceOutcome.InterruptedName
                ? Result<AttendanceSheet>.Success(sheet)
                : Result<AttendanceSheet>.Failure(AttendanceSheetErrorCodes.NotStarted,
                    "This occurrence has not started: its sheet is not opened and no mark is taken before."));

    /// <summary>
    /// Opens, after the fact, the sheet of an occurrence nobody attested, for the worker that presumes it.
    /// </summary>
    /// <remarks>
    /// Only an occurrence that ended <see cref="PresumptionDelay"/> ago is opened this way. The sheet comes
    /// with every mark <see cref="AttendanceMark.NotRecorded"/> and no outcome: the worker records
    /// the presumption through <see cref="PresumeGiven"/>.
    /// </remarks>
    /// <param name="session">The session the occurrence belongs to.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="enrollments">The enrollments of the session, whatever became of them.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="makeUps">The make-ups hosted by the session (ADR 0200).</param>
    /// <returns>The sheet, or a refusal when the occurrence is not yet presumable or was not held.</returns>
    public static Result<AttendanceSheet> OpenToPresume(
        TrainingSession session,
        TrainingOccurrenceId trainingOccurrenceId,
        IReadOnlyCollection<Enrollment> enrollments,
        DateTimeOffset now,
        IReadOnlyCollection<MakeUp>? makeUps = null)
        => Build(session, trainingOccurrenceId, enrollments, makeUps ?? [])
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

    /// <summary>
    /// Restore the missing row on an already opened sheet after the administration corrects
    /// an exclusion. Never manufacture a mark, replace an existing entry or defeat retention.
    /// </summary>
    public Result RestoreParticipant(Enrollment enrollment, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        if (enrollment.TrainingSessionId != TrainingSessionId || enrollment.CorrectedExclusions.Count == 0
            || (enrollment.Status != EnrollmentStatus.Confirmed && enrollment.Status != EnrollmentStatus.Canceled))
        {
            return Result.Failure(AttendanceSheetErrorCodes.UnknownParticipant,
                "This participant has no corrected enrollment in the session.");
        }

        if (_entries.Exists(entry => entry.EnrollmentId == enrollment.Id)
            || new EnrollmentHasDeclinedOrIsOnBreakForSpecification(TrainingOccurrenceId).IsSatisfiedBy(enrollment)
            || ParticipantRetention.AttendanceExpired(Schedule.EndsAt, Outcome, now))
        {
            return Result.Success();
        }

        _entries.Add(AttendanceEntry.Begin(enrollment.Id, enrollment.SeatOn(TrainingOccurrenceId)));
        return Result.Success();
    }

    /// <summary>Remove expired personal records while preserving the occurrence's delivery outcome.</summary>
    public Result RemoveExpiredData(DateTimeOffset now)
    {
        if (!ParticipantRetention.EvaluationExpired(Schedule.EndsAt, Outcome, now))
        {
            return Result.Success();
        }

        _evaluations.Clear();
        if (Outcome is { Note: not null } outcome)
        {
            Outcome = outcome.WithoutNote();
        }

        if (ParticipantRetention.AttendanceExpired(Schedule.EndsAt, Outcome, now))
        {
            _entries.Clear();
            _reviews.Clear();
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

    /// <summary>
    /// Declare instruction actually given before an interruption, excluding breaks. A missed replacement
    /// leaves the original sitting unaccounted for when a move interrupted it.
    /// </summary>
    public Result DeclareTaughtMinutes(TrainingSession session, TaughtMinutes minutes, UserId author, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(minutes);
        var occurrence = session.Occurrences.FirstOrDefault(day => day.Id == TrainingOccurrenceId);
        if (session.Id != TrainingSessionId || occurrence is null)
        {
            return Result.Failure(AttendanceSheetErrorCodes.UnknownOccurrence, "This sheet belongs to another occurrence.");
        }

        if (Outcome is null || (Outcome.Kind != OccurrenceOutcome.InterruptedName
            && !(Outcome.Kind == OccurrenceOutcome.NotGivenName && occurrence.InterruptedStart.HasValue)))
        {
            return Result.Failure(AttendanceSheetErrorCodes.NotInterrupted, "Only an interrupted sitting needs teaching minutes.");
        }

        if (Outcome.TaughtMinutes.HasValue)
        {
            return Result.Failure(AttendanceSheetErrorCodes.TeachingAlreadyRecorded, "The teaching duration has already been recorded.");
        }

        return RecordTeaching(Outcome, TeachingRecord.Create(minutes, author, now));
    }

    /// <summary>Resolve a disputed presumption or correct declared minutes without overwriting prior evidence.</summary>
    public Result CorrectTaughtMinutesByAdministrator(TaughtMinutes? expectedMinutes, TaughtMinutes minutes,
        AttendanceCorrectionReason reason, UserId administratorId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(minutes);
        ArgumentNullException.ThrowIfNull(reason);
        if (Outcome is not { CanCorrectTaughtMinutes: true })
        {
            return Result.Failure(AttendanceSheetErrorCodes.InvalidOutcome,
                "Only a presumption or declared teaching minutes can be corrected.");
        }

        if (Outcome.TaughtMinutes != expectedMinutes?.Value)
        {
            return Result.Failure(AttendanceSheetErrorCodes.TeachingRecordChanged,
                "The teaching duration has changed. Check it before trying again.");
        }

        if (minutes == expectedMinutes)
        {
            return Result.Failure(AttendanceSheetErrorCodes.InvalidCorrection, "A correction must change the teaching minutes.");
        }

        return RecordTeaching(Outcome, TeachingRecord.Create(minutes, administratorId, now, reason));
    }

    private Result RecordTeaching(OccurrenceOutcome outcome, Result<TeachingRecord> record)
        => record.Match(value =>
        {
            Outcome = outcome.WithTeachingRecord(value);
            return Result.Success();
        }, Result.Failure);

    /// <summary>Challenge only the participant's own entry, preserving any earlier refusal.</summary>
    public Result RequestAttendanceReview(Enrollment enrollment, UserId participant, AttendanceMark requested,
        bool appeal, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(participant);
        ArgumentNullException.ThrowIfNull(requested);
        var entry = _entries.Find(item => item.EnrollmentId == enrollment.Id);
        if (entry is null || enrollment.Participant != participant || enrollment.TrainingSessionId != TrainingSessionId
            || ParticipantRetention.AttendanceExpired(Schedule.EndsAt, Outcome, now))
        {
            return Result.Failure(ErrorCodes.NotFound, "No such attendance entry.");
        }

        var last = _reviews.FindLast(item => item.EnrollmentId == enrollment.Id);
        if (last is { Accepted: null } || appeal != (last is not null))
        {
            return ReviewConflict();
        }

        if (!AttendanceReview.CanRequest(Schedule, Outcome, last, now))
        {
            return Result.Failure(AttendanceSheetErrorCodes.ReviewClosed, "The attendance review window is closed.");
        }

        return AttendanceReview.Create(enrollment.Id, participant, entry.Mark, requested, now, appeal).Match(review =>
        {
            _reviews.Add(review);
            return Result.Success();
        }, Result.Failure);
    }

    /// <summary>Apply a decision only to the request and current mark the administrator saw.</summary>
    public Result DecideAttendanceReview(EnrollmentId enrollmentId, ReviewedMark expected,
        DateTimeOffset requestedAt, bool appeal, bool accepted, AttendanceCorrectionReason? reason,
        UserId administrator, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(enrollmentId);
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(administrator);
        var index = _reviews.FindLastIndex(item => item.EnrollmentId == enrollmentId);
        if (index < 0 || ParticipantRetention.AttendanceExpired(Schedule.EndsAt, Outcome, now))
        {
            return Result.Failure(ErrorCodes.NotFound, "No such attendance review.");
        }

        var pending = _reviews[index];
        var entry = _entries.Find(item => item.EnrollmentId == enrollmentId);
        if (pending.Accepted.HasValue || pending.RequestedAt != requestedAt || pending.Appeal != appeal
            || entry is null || entry.Mark != expected.Mark || entry.Corrections.Count != expected.Revision)
        {
            return ReviewConflict();
        }

        return AttendanceReview.Create(enrollmentId, pending.Participant, pending.Original, pending.Requested,
            requestedAt, appeal, administrator, now, accepted).Match(decision =>
        {
            // A trainer may already have supplied the requested mark. Never invent another change.
            var result = !accepted || expected.Mark == pending.Requested
                ? Result.Success()
                : reason is null
                    ? Result.Failure(AttendanceSheetErrorCodes.InvalidCorrectionReason, "Enter a correction reason.")
                    : ReplaceMark(enrollmentId, expected.Mark, pending.Requested, reason, administrator, now,
                        maySupply: AttendanceMark.CanSupplyOnReview(Schedule, Outcome, now));
            return result.Bind(() =>
            {
                _reviews[index] = decision;
                return Result.Success();
            });
        }, Result.Failure);
    }

    private static Result ReviewConflict()
        => Result.Failure(ErrorCodes.ConcurrencyConflict, "The request or mark changed. Read it again.");

    /// <summary>Correct an existing mark after checking the version the administrator reviewed.</summary>
    public Result CorrectMarkByAdministrator(EnrollmentId enrollmentId, AttendanceMark expectedMark,
        AttendanceMark mark, AttendanceCorrectionReason reason, UserId administratorId, DateTimeOffset now)
        => ReplaceMark(enrollmentId, expectedMark, mark, reason, administratorId, now, maySupply: false);

    private Result ReplaceMark(EnrollmentId enrollmentId, AttendanceMark expectedMark,
        AttendanceMark mark, AttendanceCorrectionReason reason, UserId administratorId, DateTimeOffset now, bool maySupply)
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

        if (entry.Mark == AttendanceMark.NotRecorded && !maySupply)
        {
            return Result.Failure(AttendanceSheetErrorCodes.InvalidCorrection, AttendanceCorrection.MustReplaceARecordedMark);
        }

        return ReplaceEntry(index, entry.WithCorrection(mark, administratorId, now, reason));
    }

    /// <summary>Record observations or correct an existing revision within the author's window.</summary>
    public Result RecordTime(EnrollmentId enrollmentId, AttendanceTime time, int expectedRevision, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(enrollmentId);
        ArgumentNullException.ThrowIfNull(time);
        if (time.Schedule != Schedule || time.RecordedAt != now)
        {
            return Result.Failure(AttendanceSheetErrorCodes.InvalidAttendanceTime, "Review the current occurrence times.");
        }

        if (time.Reason is null)
        {
            return ChangeEntry(enrollmentId, now, entry => entry.WithTime(time, expectedRevision));
        }

        var index = _entries.FindIndex(entry => entry.EnrollmentId == enrollmentId);
        if (index < 0)
        {
            return Result.Failure(ErrorCodes.NotFound, "This enrollment has no attendance entry.");
        }

        return AttendanceMark.CanCorrectAsAdministrator(Schedule, Outcome, now)
            ? ReplaceEntry(index, _entries[index].WithTime(time, expectedRevision))
            : Result.Failure(AttendanceSheetErrorCodes.RecordingClosed, "Attendance recording is closed for this occurrence.");
    }

    /// <summary>Append a private observation even for an absence, without assigning a score.</summary>
    public Result RecordObservation(EnrollmentId enrollmentId, AttendanceObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        return ChangeEntry(enrollmentId, observation.RecordedAt, entry => entry.WithObservation(observation));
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
            return Result.Failure(AttendanceSheetErrorCodes.UnknownParticipant, "This enrollment held no seat for that occurrence.");
        }

        return ReplaceEntry(index, change(_entries[index]));
    }

    private Result ReplaceEntry(int index, Result<AttendanceEntry> entryResult)
    {
        return entryResult.Match(
            updated =>
            {
                var absenceCorrected = !updated.IsGuest && _entries[index].Mark == AttendanceMark.Absent && updated.Mark != AttendanceMark.Absent;
                _entries[index] = updated;

                // The one fact of a sheet another aggregate answers: a make-up has nothing left to make up (ADR 0200).
                if (absenceCorrected)
                {
                    AddDomainEvent(new AbsenceCorrectedDomainEvent(updated.EnrollmentId, TrainingOccurrenceId));
                }

                return Result.Success();
            },
            Result.Failure);
    }

    /// <summary>Record or revise the assessment of one attendee without changing the occurrence's outcome.</summary>
    /// <param name="evaluation">The revision, already valid. The instant it was recorded decides whether the window is open.</param>
    /// <param name="status">The present status of the session.</param>
    /// <returns>Success, or a refusal when the window is closed or the participant did not attend.</returns>
    public Result Evaluate(OccurrenceEvaluation evaluation, TrainingSessionStatus status)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (!OccurrenceEvaluation.IsOpenAt(status, Schedule, evaluation.RecordedAt))
        {
            return Result.Failure(AttendanceSheetErrorCodes.EvaluationClosed, "The evaluation window is closed for this occurrence.");
        }

        var entry = _entries.Find(candidate => candidate.EnrollmentId == evaluation.EnrollmentId);
        if (entry is { IsGuest: true })
        {
            return Result.Failure(AttendanceSheetErrorCodes.GuestNotEvaluated,
                "A participant making up a class is assessed in their own session.");
        }

        if (entry is null || !OccurrenceEvaluation.Accepts(entry.Mark, Outcome))
        {
            return Result.Failure(AttendanceSheetErrorCodes.AttendanceRequired,
                "Mark the participant present or late before evaluating them.");
        }

        var previous = _evaluations.FindLast(item => item.EnrollmentId == evaluation.EnrollmentId);
        if (previous is null || previous.Score != evaluation.Score || previous.Comment != evaluation.Comment
            || !previous.Motives.SequenceEqual(evaluation.Motives))
        {
            _evaluations.Add(evaluation);
        }

        return Result.Success();
    }

    /// <summary>
    /// Closes the sheet, which attests that the occurrence was given.
    /// </summary>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal when the occurrence has not ended or already has its outcome.</returns>
    public Result Close(DateTimeOffset now)
        => EnsureItCanBeSettled(now).Tap(() => Outcome = OccurrenceOutcome.Given(now));

    /// <summary>
    /// Declares that the occurrence was not given.
    /// </summary>
    /// <param name="cause">Why.</param>
    /// <param name="note">What the trainer wrote, which stays confidential.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal when the occurrence has not ended or already has its outcome.</returns>
    public Result DeclareNotGiven(NotGivenCause cause, CancellationNote? note, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(cause);

        return EnsureItCanBeSettled(now).Tap(() =>
        {
            Outcome = OccurrenceOutcome.NotGiven(cause, note, now);
            AddDomainEvent(new OccurrenceNotGivenDomainEvent(TrainingSessionId, TrainingOccurrenceId));
        });
    }

    /// <summary>
    /// Updates the sheet to the occurrence's new schedule.
    /// </summary>
    /// <remarks>
    /// A trainer can move an occurrence already under way for an unforeseen reason. Existing marks
    /// stay on the sheet. Recording resumes at the new start, and closing and presumption follow
    /// the new end (ADR 0150). An occurrence with an outcome cannot move.
    /// </remarks>
    /// <param name="schedule">The occurrence's new schedule.</param>
    /// <returns>Success, or a refusal when the occurrence already has its outcome.</returns>
    public Result Reschedule(OccurrenceSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        return EnsureNoOutcome().Tap(() => Schedule = schedule);
    }

    /// <summary>
    /// Presumes the occurrence given, because nobody attested it within <see cref="PresumptionDelay"/>.
    /// </summary>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal when the delay has not passed or the occurrence already has its outcome.</returns>
    public Result PresumeGiven(DateTimeOffset now)
        => EnsureNoOutcome().Bind(() => EnsurePresumable(now)).Tap(() => Outcome = OccurrenceOutcome.PresumedGiven(now));

    /// <summary>
    /// Records a cancellation during this occurrence. The entries and their marks stay intact.
    /// </summary>
    /// <param name="session">The canceled session whose occurrence this sheet records.</param>
    /// <returns>Success, or a refusal for another occurrence, an occurrence outside the cancellation or a final outcome.</returns>
    public Result Interrupt(TrainingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var occurrence = session.Occurrences.FirstOrDefault(candidate => candidate.Id == TrainingOccurrenceId);
        if (session.Id != TrainingSessionId || occurrence is null)
        {
            return Result.Failure(AttendanceSheetErrorCodes.UnknownOccurrence, "This sheet belongs to another occurrence.");
        }

        if (session.Cancellation is not { } cancellation
            || cancellation.CanceledAt < occurrence.FirstStart || cancellation.CanceledAt >= occurrence.Schedule.EndsAt)
        {
            return Result.Failure(AttendanceSheetErrorCodes.NotInterrupted, "This occurrence was not interrupted by a cancellation.");
        }

        return EnsureNoOutcome().Tap(() => Outcome = OccurrenceOutcome.Interrupted(cancellation.CanceledAt));
    }

    private static Result<AttendanceSheet> Build(
        TrainingSession session,
        TrainingOccurrenceId trainingOccurrenceId,
        IReadOnlyCollection<Enrollment> enrollments,
        IReadOnlyCollection<MakeUp> makeUps)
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

        if (occurrence.NeedsReplacement || !WasHeld(session, occurrence))
        {
            return Result<AttendanceSheet>.Failure(AttendanceSheetErrorCodes.OccurrenceNotHeld,
                "This occurrence did not take place. Its session is not published or was canceled before the occurrence started, or the occurrence awaits a trainer or a new date.");
        }

        var sheet = new AttendanceSheet(AttendanceSheetId.Generate(), session.Id, trainingOccurrenceId, occurrence.ReplacementTrainerId ?? session.TrainerId)
        {
            Schedule = schedule,
        };

        var declinedOrOnBreak = new EnrollmentHasDeclinedOrIsOnBreakForSpecification(trainingOccurrenceId);
        foreach (var enrollment in enrollments.Where(candidate => candidate.TrainingSessionId == session.Id
                     && !declinedOrOnBreak.IsSatisfiedBy(candidate) && WasEnrolledAt(candidate, occurrence.FirstStart)))
        {
            sheet._entries.Add(AttendanceEntry.Begin(enrollment.Id, enrollment.SeatOn(trainingOccurrenceId)));
        }

        // A participant of another session holds a place for this one class (ADR 0200).
        foreach (var guest in makeUps.Where(candidate => candidate.Status == MakeUpStatus.Booked
                     && candidate.Host?.TrainingOccurrenceId == trainingOccurrenceId))
        {
            sheet._entries.Add(AttendanceEntry.Begin(guest.EnrollmentId, guest.Seat!, isGuest: true));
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

    // The enrollment may have ended since this occurrence began, without erasing the earlier attendance.
    private static bool WasEnrolledAt(Enrollment enrollment, DateTimeOffset firstStart)
        => enrollment.Status == EnrollmentStatus.Confirmed
           || (enrollment.Status == EnrollmentStatus.Canceled && enrollment.CanceledAt >= firstStart)
           || (enrollment.Status == EnrollmentStatus.Left && enrollment.LeftAt >= firstStart)
           || (enrollment.Status == EnrollmentStatus.Excluded && enrollment.ExcludedAt >= firstStart);

    private Result EnsureItCanBeSettled(DateTimeOffset now)
        => EnsureNoOutcome().Bind(() => Schedule.EndsAt <= now
            ? Result.Success()
            : Result.Failure(AttendanceSheetErrorCodes.NotOver, "This occurrence has not ended: its sheet cannot be closed before."));

    private Result EnsureNoOutcome()
        => Outcome is null
            ? Result.Success()
            : Result.Failure(AttendanceSheetErrorCodes.AlreadyHasOutcome, "This occurrence already has a final outcome.");

    private Result EnsurePresumable(DateTimeOffset now)
        => Schedule.EndsAt + PresumptionDelay <= now
            ? Result.Success()
            : Result.Failure(AttendanceSheetErrorCodes.NotYetPresumable,
                "An occurrence nobody attested is presumed given seven days after it ends.");
}
