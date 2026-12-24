using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

public static partial class TrainingSessionPlanningDomainService
{
    /// <summary>Release the assigned trainer immediately when the class cannot take place at the scheduled time.</summary>
    public static Result PostponeWithoutDate(TrainingSession session, TrainerCalendar calendar,
        TrainingOccurrenceId id, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentNullException.ThrowIfNull(id);

        return session.PostponeWithoutDate(id, calendar.Id, now, () => calendar.Release(id));
    }

    /// <summary>
    /// Calls off one occurrence and frees the trainer who was to teach it, leaving the others as
    /// they are (ADR 0194).
    /// </summary>
    /// <param name="session">The session that goes on without the occurrence.</param>
    /// <param name="calendar">The calendar of the trainer assigned to the occurrence.</param>
    /// <param name="id">The occurrence.</param>
    /// <param name="cancellation">Why, when and by whom.</param>
    /// <param name="notGiven">The session's occurrences recorded as not given.</param>
    /// <returns>Success, or the session's rule that refused it.</returns>
    /// <exception cref="ArgumentException">The calendar is another trainer's: a defect of the caller.</exception>
    public static Result CancelOccurrence(TrainingSession session, TrainerCalendar calendar, TrainingOccurrenceId id,
        SessionCancellation cancellation, IReadOnlyCollection<TrainingOccurrenceId> notGiven)
    {
        EnsureTheCalendarIsTheAssignedTrainers(session, calendar, id);
        ArgumentNullException.ThrowIfNull(cancellation);
        ArgumentNullException.ThrowIfNull(notGiven);

        return session.CancelOccurrence(id, cancellation, notGiven, () => calendar.Release(id));
    }

    /// <summary>Release the missed slot when the deadline, rather than a user action, triggered the postponement.</summary>
    public static Result ReleasePostponed(
        TrainingSession session, TrainerCalendar calendar, TrainerReplacementChangedDomainEvent notification)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(notification);
        ArgumentNullException.ThrowIfNull(calendar);

        if (session.Id != notification.SessionId || notification.Outcome != ReplacementOutcome.Postponed
            || notification.CalendarToRelease != calendar.Id
            || notification.TrainingOccurrenceId is not { } id)
        {
            return Result.Failure(TrainingSessionErrorCodes.InvalidReplacement, "This calendar did not hold the postponed class.");
        }

        // A replay must not free a new appointment for the same occurrence.
        return session.Occurrences.Any(item => item.Id == id && item.PostponedAt is not null && item.Schedule == notification.FirstSlot)
            && calendar.Commitments.Any(item => item.TrainingOccurrenceId == id
                && item.TrainingSessionId == notification.SessionId && item.Schedule == notification.FirstSlot)
            ? calendar.Release(id)
            : Result.Success();
    }

    /// <summary>Check the entire selection without reserving any time until the colleague agrees.</summary>
    public static Result ProposeReplacement(TrainingSession session, TrainerCalendar candidate,
        UserId requestedBy, IReadOnlyCollection<TrainingOccurrenceId> selection, DateTimeOffset now, OccurrenceSchedule? schedule = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(requestedBy);
        ArgumentNullException.ThrowIfNull(selection);

        return session.ProposeReplacement(candidate.Id, requestedBy, selection, now, schedule,
            selected => CheckSelection(session, candidate, selected, now, false, schedule));
    }

    /// <summary>Settle an invitation and move the commitments only when the entire selection still fits.</summary>
    public static Result AnswerReplacement(TrainingSession session, TrainerCalendar candidate,
        TrainerReplacementId proposalId, bool accept, bool eligible,
        IReadOnlyDictionary<TrainerId, TrainerCalendar> previous, DateTimeOffset now, UserId candidateAccount)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(candidateAccount);

        return session.AnswerReplacement(proposalId, candidate.Id, accept, now, selected =>
        {
            if (!eligible || selected.Any(item => !previous.ContainsKey(item.ReplacementTrainerId ?? session.TrainerId)))
            {
                return Result.Failure(TrainingSessionErrorCodes.InvalidReplacement, "The colleague cannot take this assignment.");
            }

            var schedule = session.Replacements.Single(item => item.Id == proposalId).ProposedSchedule;
            return CheckSelection(session, candidate, selected, now, true, schedule).Bind(() =>
            {
                var result = Result.Success();
                foreach (var item in selected)
                {
                    // A suspended substitute may have released the slot while the principal's return
                    // was still awaiting consent. Never release the newly made reservation.
                    var former = item.ReplacementTrainerId ?? session.TrainerId;
                    if (former != candidate.Id)
                    {
                        result = result.Bind(() => previous[former].Release(item.Id));
                    }
                }

                return result.Bind(() => session.ReleaseWaitingEntry(candidateAccount, now));
            });
        });
    }

    /// <summary>
    /// The trainer teaches a class they had reported they would miss. Its time is reserved again when a
    /// colleague's withdrawal had left it with nobody (SES-36).
    /// </summary>
    /// <param name="session">The session whose class needs a trainer.</param>
    /// <param name="calendar">The calendar of the session's trainer.</param>
    /// <param name="id">The class.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or the rule of the session or the calendar that refused it.</returns>
    public static Result TakeBackAbsence(TrainingSession session, TrainerCalendar calendar, TrainingOccurrenceId id, DateTimeOffset now)
    {
        EnsureTheCalendarIsTheTrainers(session, calendar);
        ArgumentNullException.ThrowIfNull(id);

        return session.TakeBackAbsence(id, now, occurrence => Holds(calendar, id)
            ? Result.Success()
            : CheckSelection(session, calendar, [occurrence], now, true, null));
    }

    /// <summary>Asks the colleague who teaches a class to give it back, once it is known to fit the trainer's calendar (SES-37).</summary>
    /// <param name="session">The session whose class a colleague teaches.</param>
    /// <param name="calendar">The calendar of the session's trainer. Nothing is reserved yet.</param>
    /// <param name="requestedBy">The trainer's account.</param>
    /// <param name="id">The class.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or the rule of the session or the calendar that refused it.</returns>
    public static Result RequestReturn(
        TrainingSession session, TrainerCalendar calendar, UserId requestedBy, TrainingOccurrenceId id, DateTimeOffset now)
    {
        EnsureTheCalendarIsTheTrainers(session, calendar);
        ArgumentNullException.ThrowIfNull(requestedBy);
        ArgumentNullException.ThrowIfNull(id);

        return session.RequestReturn(id, requestedBy, now,
            occurrence => CheckSelection(session, calendar, [occurrence], now, false, null));
    }

    /// <summary>
    /// Applies the answer of the colleague who teaches the class. If they agree, the trainer's time is
    /// reserved and theirs is freed in the same decision (SES-37).
    /// </summary>
    /// <param name="session">The session whose class was asked back.</param>
    /// <param name="colleague">The calendar of the colleague who answers.</param>
    /// <param name="trainer">The calendar of the session's trainer.</param>
    /// <param name="requestId">The request answered.</param>
    /// <param name="accept">Whether the colleague gives the class back.</param>
    /// <param name="available">Whether the trainer is active and free of seats at that time.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success with the outcome on the request, or why there is nothing to answer.</returns>
    public static Result AnswerReturn(TrainingSession session, TrainerCalendar colleague, TrainerCalendar trainer,
        TrainerReplacementId requestId, bool accept, bool available, DateTimeOffset now)
    {
        EnsureTheCalendarIsTheTrainers(session, trainer);
        ArgumentNullException.ThrowIfNull(colleague);
        ArgumentNullException.ThrowIfNull(requestId);

        return session.AnswerReturn(requestId, colleague.Id, accept, now, occurrence => available
            ? CheckSelection(session, trainer, [occurrence], now, true, null).Bind(() => colleague.Release(occurrence.Id))
            : Result.Failure(TrainingSessionErrorCodes.InvalidReplacement, "The trainer cannot teach this class."));
    }

    /// <summary>
    /// The colleague who agreed to teach a class gives it up before it starts. Their time is freed in the same
    /// decision, and the class awaits cover again (SES-38).
    /// </summary>
    /// <param name="session">The session whose class the colleague holds.</param>
    /// <param name="colleague">The calendar of the colleague who gives it up.</param>
    /// <param name="id">The class.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or the rule of the session that refused it.</returns>
    public static Result GiveUpClass(TrainingSession session, TrainerCalendar colleague, TrainingOccurrenceId id, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(colleague);
        ArgumentNullException.ThrowIfNull(id);

        return session.GiveUpClass(id, colleague.Id, now, () => colleague.Release(id));
    }

    private static bool Holds(TrainerCalendar calendar, TrainingOccurrenceId id)
        => calendar.Commitments.Any(item => item.TrainingOccurrenceId == id);

    private static Result CheckSelection(TrainingSession session, TrainerCalendar calendar,
        IReadOnlyCollection<TrainingOccurrence> selected, DateTimeOffset now, bool commit, OccurrenceSchedule? schedule)
    {
        var pending = new List<CalendarCommitment>();
        var result = Result.Success();
        foreach (var item in selected)
        {
            result = result.Bind(() => calendar.CheckReservation(session.Id, item.Id, schedule ?? item.Schedule,
                AddressOf(session, session.Delivery, item.Id), pending));
        }

        return result.Bind(() => commit
            ? calendar.ReserveAll(pending, now)
            : CalendarAvailability.CheckJourneys(calendar.Commitments.Select(item => (item.Schedule, item.Address, false))
                .Concat(pending.Select(item => (item.Schedule, item.Address, true))).OrderBy(item => item.Schedule.StartsAt), now));
    }

    /// <summary>Withdraw a suspended colleague from future appointments and reopen the search.</summary>
    public static Result WithdrawSubstitute(TrainingSession session, TrainerCalendar calendar, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(calendar);

        return session.WithdrawSubstitute(calendar.Id, now, calendar.Release);
    }

    /// <summary>Cancellation frees all commitments held by a substitute.</summary>
    public static Result ReleaseReplacement(TrainingSession session, TrainerCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(calendar);

        return session.Cancellation is null
            ? Result.Failure(TrainingSessionErrorCodes.InvalidReplacement, "The session is still scheduled.")
            : calendar.ReleaseSession(session.Id);
    }
}
