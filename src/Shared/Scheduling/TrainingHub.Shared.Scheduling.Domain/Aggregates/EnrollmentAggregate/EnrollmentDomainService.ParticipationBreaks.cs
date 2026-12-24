using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

// Breaks from a session the participant stays enrolled in (ADR 0199). No seat moves: the session
// supplies its occurrences, and the enrollment alone changes.
public static partial class EnrollmentDomainService
{
    /// <summary>
    /// Asks for a break: the consecutive occurrences to miss, and the one the participant comes back
    /// for. Nothing changes until the trainer approves it.
    /// </summary>
    /// <param name="session">The session the enrollment is for.</param>
    /// <param name="enrollment">The enrollment, which stays confirmed.</param>
    /// <param name="occurrences">The occurrences to miss, as the participant was shown them.</param>
    /// <param name="returnOccurrence">The occurrence they come back for, as they were shown it.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal: the session is over, the enrollment holds no seat, a break is already
    /// open, a date changed since it was read, an occurrence has begun, the break covers the first
    /// occurrence, or it skips one before the return.
    /// </returns>
    /// <exception cref="ArgumentException">The enrollment is for another session: a defect of the caller.</exception>
    public static Result RequestBreak(
        TrainingSession session,
        Enrollment enrollment,
        IReadOnlyCollection<BreakOccurrence> occurrences,
        BreakOccurrence returnOccurrence,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(occurrences);
        ArgumentNullException.ThrowIfNull(returnOccurrence);

        return EnsureItTakesBreaks(session, enrollment)
            .Bind(() => EnsureTheBreakFits(session, enrollment, [.. occurrences.OrderBy(day => day.StartsAt)], returnOccurrence, now))
            .Bind(() => ParticipationBreak.Create(occurrences, returnOccurrence, now).Match(
                requested => enrollment.RequestBreak(requested, ParticipationBreak.YetToBeginIn(session, now)),
                Result.Failure));
    }

    /// <summary>
    /// Records the answer of the trainer responsible for the session. The seats are kept whatever
    /// they answer.
    /// </summary>
    /// <param name="session">The session the enrollment is for.</param>
    /// <param name="enrollment">The enrollment, which stays confirmed.</param>
    /// <param name="trainer">The trainer who answers.</param>
    /// <param name="requestedAt">When the request they read was made.</param>
    /// <param name="approved">Whether they approve it.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal: the trainer is not responsible for the session, the request changed or
    /// was answered, or, to approve it, one of its occurrences changed or has begun.
    /// </returns>
    /// <exception cref="ArgumentException">The enrollment is for another session: a defect of the caller.</exception>
    public static Result DecideBreak(
        TrainingSession session,
        Enrollment enrollment,
        TrainerId trainer,
        DateTimeOffset requestedAt,
        bool approved,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(trainer);

        return EnsureItTakesBreaks(session, enrollment).Bind(() =>
        {
            if (trainer != session.TrainerId)
            {
                return Result.Failure(EnrollmentErrorCodes.NotAuthorized, "You cannot make this decision for this enrollment.");
            }

            if (enrollment.ParticipationBreaks.LastOrDefault() is not { IsPending: true } pending || pending.RequestedAt != requestedAt)
            {
                return BreakChanged("This request changed or was already answered. Review the participant.");
            }

            return (approved ? EnsureItMayStillBeApproved(session, enrollment, pending, now) : Result.Success())
                .Bind(() => BreakDecision.Create(trainer, pending.RequestedAt, now, approved).Match(
                    decision => enrollment.DecideBreak(pending, decision), Result.Failure));
        });
    }

    /// <summary>Takes back a request the trainer has not answered.</summary>
    /// <param name="session">The session the enrollment is for.</param>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, also when it was already taken back, or a refusal once it was answered.</returns>
    /// <exception cref="ArgumentException">The enrollment is for another session: a defect of the caller.</exception>
    public static Result RetractBreak(TrainingSession session, Enrollment enrollment, DateTimeOffset now)
        => EnsureItTakesBreaks(session, enrollment).Bind(() => enrollment.RetractBreak(now));

    /// <summary>
    /// Brings a participant back early, on their word alone. Their seat was kept, so nothing can
    /// refuse it for want of room or for another commitment.
    /// </summary>
    /// <param name="session">The session the enrollment is for.</param>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, also when nothing was left to give back, or a refusal when no break was approved.</returns>
    /// <exception cref="ArgumentException">The enrollment is for another session: a defect of the caller.</exception>
    public static Result ReturnFromBreak(TrainingSession session, Enrollment enrollment, DateTimeOffset now)
        => EnsureItTakesBreaks(session, enrollment)
            .Bind(() => enrollment.ReturnFromBreak(now, ParticipationBreak.YetToBeginIn(session, now)));

    // Ends the open break with the enrollment, in the change that ended it.
    private static Result EndWithItsBreak(TrainingSession session, Enrollment enrollment, DateTimeOffset now, Func<Result> endEnrollment)
        => endEnrollment().Bind(() => enrollment.CloseBreaks(now, ParticipationBreak.YetToBeginIn(session, now)));

    private static Result EnsureItTakesBreaks(TrainingSession session, Enrollment enrollment)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(enrollment);

        if (enrollment.TrainingSessionId != session.Id)
        {
            throw new ArgumentException("The enrollment is for another session.", nameof(enrollment));
        }

        return session.EnsureNotFinal().Bind(() => enrollment.Status != EnrollmentStatus.Confirmed
            ? Enrollment.NotActive()
            : Result.Success());
    }

    // An approval answers what the participant asked for. Whatever moved since, they are asked again.
    private static Result EnsureItMayStillBeApproved(TrainingSession session, Enrollment enrollment, ParticipationBreak pending, DateTimeOffset now)
        => EnsureTheBreakFits(session, enrollment, pending.Occurrences, pending.ReturnOccurrence, now).Match(
            Result.Success,
            errors => errors.Any(error => error.ErrorCode == TrainingSessionErrorCodes.OccurrenceStarted)
                ? Result.Failure(errors)
                : BreakChanged("The classes changed since this break was requested. Refuse it, and ask the participant for a new request."));

    private static Result EnsureTheBreakFits(
        TrainingSession session,
        Enrollment enrollment,
        IReadOnlyList<BreakOccurrence> missed,
        BreakOccurrence returnOccurrence,
        DateTimeOffset now)
    {
        var shownResult = missed.Append(returnOccurrence).Aggregate(
            Result.Success(), (checkedResult, shown) => checkedResult.Bind(() => EnsureItIsAsShown(session, enrollment, shown, now)));

        return shownResult.Bind(() =>
        {
            TrainingOccurrence[] expected = [.. session.Occurrences
                .Where(day => !day.AwaitsNewDate && !enrollment.HasDeclined(day.Id))
                .OrderBy(day => day.Schedule.StartsAt)];

            if (missed.Count > 0 && !session.HasBegun(now) && expected[0].Id == missed[0].TrainingOccurrenceId)
            {
                return Result.Failure(EnrollmentErrorCodes.InvalidBreak,
                    "A break cannot cover your first class. Withdraw from the session or choose another one.");
            }

            // Every class between the first one missed and the return belongs to the break, so the
            // participant and the trainer read the same interruption.
            var between = expected
                .SkipWhile(day => day.Id != missed[0].TrainingOccurrenceId)
                .TakeWhile(day => day.Id != returnOccurrence.TrainingOccurrenceId)
                .Select(day => day.Id);

            return missed.Count > 0 && between.SequenceEqual(missed.Select(day => day.TrainingOccurrenceId))
                ? Result.Success()
                : Result.Failure(EnrollmentErrorCodes.InvalidBreak,
                    "Choose every class between the first one you miss and the class you come back for.");
        });
    }

    private static Result EnsureItIsAsShown(TrainingSession session, Enrollment enrollment, BreakOccurrence shown, DateTimeOffset now)
    {
        var id = shown.TrainingOccurrenceId;
        if (session.Occurrences.SingleOrDefault(day => day.Id == id) is not { } occurrence)
        {
            return session.CanceledOccurrences.Any(canceled => canceled.TrainingOccurrenceId == id)
                ? DateChanged()
                : TrainingSession.UnknownOccurrence();
        }

        return enrollment.EnsureTheOccurrenceIsHeld(id).Bind(() =>
        {
            if (occurrence.AwaitsNewDate || occurrence.Schedule.StartsAt != shown.StartsAt)
            {
                return DateChanged();
            }

            return occurrence.FirstStart > now
                ? Result.Success()
                : Result.Failure(TrainingSessionErrorCodes.OccurrenceStarted, "A class of this break has started. Choose later classes.");
        });
    }

    private static Result BreakChanged(ErrorSentence reason) => Result.Failure(EnrollmentErrorCodes.BreakChanged, reason);

    private static Result DateChanged()
        => BreakChanged("The date of a class changed since you read it. Review the latest dates before asking.");
}
