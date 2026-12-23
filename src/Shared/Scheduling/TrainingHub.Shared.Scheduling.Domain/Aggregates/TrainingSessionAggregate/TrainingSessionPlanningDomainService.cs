using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Changes a session's occurrences and its trainer's commitments as one — the decision neither
/// aggregate can own.
/// </summary>
/// <remarks>
/// <para>
/// Whether an occurrence may be planned, moved or rescheduled is answered by two aggregates at
/// once: the session knows its own rules — frozen schedule, notice, enrollment — and cannot see
/// the trainer's other sessions; the calendar knows where the trainer is committed and nothing
/// about the session. Each operation here asks the session first, then the calendar, and changes
/// the session last, so a refusal from either leaves both as they were and names the session's
/// rule whenever one applies (ADR 0117).
/// </para>
/// <para>
/// Static and stateless like <c>TrainingTransferDomainService</c> (ADR 0036): the two aggregates
/// and the present instant arrive as parameters, and the domain names no lifetime. Every behavior
/// it reaches is internal to the domain, so this is the only public path to changing what a
/// trainer is committed to, and a caller cannot plan an occurrence and forget the calendar. Both
/// application styles call it, which is what keeps the rule written once.
/// </para>
/// <para>
/// The calendar passed in must be the trainer's own: handing in another is a defect of the
/// caller, not a business refusal, and it throws.
/// </para>
/// </remarks>
public static partial class TrainingSessionPlanningDomainService
{
    /// <summary>
    /// Plans a new occurrence of a session, and commits its trainer to it.
    /// </summary>
    /// <param name="trainingSession">The session the occurrence is added to.</param>
    /// <param name="trainerCalendar">The calendar of the session's trainer.</param>
    /// <param name="occurrenceId">The identifier of the new occurrence.</param>
    /// <param name="schedule">When it takes place.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or the rule of the session or of the calendar that refused it.</returns>
    public static Result PlanOccurrence(
        TrainingSession trainingSession,
        TrainerCalendar trainerCalendar,
        TrainingOccurrenceId occurrenceId,
        OccurrenceSchedule schedule,
        DateTimeOffset now)
    {
        EnsureTheCalendarIsTheTrainers(trainingSession, trainerCalendar);
        ArgumentNullException.ThrowIfNull(occurrenceId);
        ArgumentNullException.ThrowIfNull(schedule);

        return trainingSession.PlanOccurrence(occurrenceId, schedule, now,
            () => trainerCalendar.Reserve(trainingSession.Id, occurrenceId, schedule, trainingSession.Delivery?.Location?.Address, now));
    }

    /// <summary>Checks the full selection before either the session or the calendar changes.</summary>
    public static Result AddOccurrences(
        TrainingSession trainingSession,
        TrainerCalendar trainerCalendar,
        IReadOnlyList<Result<OccurrenceSchedule>> schedules,
        DateTimeOffset now)
    {
        EnsureTheCalendarIsTheTrainers(trainingSession, trainerCalendar);
        ArgumentNullException.ThrowIfNull(schedules);

        var pending = new List<CalendarCommitment>();
        return trainingSession.AddOccurrences(schedules, now,
            (id, schedule) => trainerCalendar.CheckReservation(
                trainingSession.Id, id, schedule, trainingSession.Delivery?.Location?.Address, pending),
            () => trainerCalendar.ReserveAll(pending, now));
    }

    /// <summary>
    /// Changes when an occurrence takes place, by an ordinary edit, and moves its trainer's
    /// commitment with it.
    /// </summary>
    /// <param name="trainingSession">The session the occurrence belongs to.</param>
    /// <param name="trainerCalendar">The calendar of the session's trainer.</param>
    /// <param name="occurrenceId">The occurrence to change.</param>
    /// <param name="schedule">Its new schedule.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or the rule of the session or of the calendar that refused it.</returns>
    public static Result ChangeOccurrenceSchedule(
        TrainingSession trainingSession,
        TrainerCalendar trainerCalendar,
        TrainingOccurrenceId occurrenceId,
        OccurrenceSchedule schedule,
        DateTimeOffset now)
    {
        EnsureTheCalendarIsTheTrainers(trainingSession, trainerCalendar);
        ArgumentNullException.ThrowIfNull(occurrenceId);
        ArgumentNullException.ThrowIfNull(schedule);

        return trainingSession.ChangeOccurrenceSchedule(occurrenceId, schedule, now,
            () => trainerCalendar.Move(trainingSession.Id, occurrenceId, schedule, AddressOf(trainingSession, trainingSession.Delivery, occurrenceId), now));
    }

    /// <summary>
    /// Takes an occurrence out of a session, and frees its trainer from it.
    /// </summary>
    /// <param name="trainingSession">The session the occurrence belongs to.</param>
    /// <param name="trainerCalendar">The calendar of the session's trainer.</param>
    /// <param name="occurrenceId">The occurrence to remove.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or the rule of the session or of the calendar that refused it.</returns>
    public static Result RemoveOccurrence(
        TrainingSession trainingSession,
        TrainerCalendar trainerCalendar,
        TrainingOccurrenceId occurrenceId,
        DateTimeOffset now)
    {
        EnsureTheCalendarIsTheTrainers(trainingSession, trainerCalendar);
        ArgumentNullException.ThrowIfNull(occurrenceId);

        return trainingSession.RemoveOccurrence(occurrenceId, now)
            .Bind(() => trainerCalendar.Release(occurrenceId));
    }

    /// <summary>
    /// Moves an occurrence of a published session and keeps the trace of it, and moves its
    /// trainer's commitment with it.
    /// </summary>
    /// <param name="trainingSession">The session the occurrence belongs to.</param>
    /// <param name="trainerCalendar">The calendar of the session's trainer.</param>
    /// <param name="occurrenceId">The occurrence to move.</param>
    /// <param name="newSchedule">When it will take place instead.</param>
    /// <param name="reason">Whether the move is planned or unforeseen.</param>
    /// <param name="rescheduledBy">The account recording the move.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="note">What that person chose to write about it, if anything. Confidential.</param>
    /// <returns>Success, or the rule of the session or of the calendar that refused it.</returns>
    public static Result RescheduleOccurrence(
        TrainingSession trainingSession,
        TrainerCalendar trainerCalendar,
        TrainingOccurrenceId occurrenceId,
        OccurrenceSchedule newSchedule,
        RescheduleReason reason,
        UserId rescheduledBy,
        DateTimeOffset now,
        RescheduleNote? note = null)
    {
        EnsureTheCalendarIsTheTrainers(trainingSession, trainerCalendar);
        ArgumentNullException.ThrowIfNull(occurrenceId);
        ArgumentNullException.ThrowIfNull(newSchedule);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(rescheduledBy);

        return trainingSession.RescheduleOccurrence(occurrenceId, newSchedule, reason, rescheduledBy, now, note,
            () => trainerCalendar.Move(trainingSession.Id, occurrenceId, newSchedule, AddressOf(trainingSession, trainingSession.Delivery, occurrenceId), now));
    }

    /// <summary>
    /// Calls off a published session that has not taken place, and frees its trainer from every
    /// occurrence it held.
    /// </summary>
    /// <param name="trainingSession">The session.</param>
    /// <param name="trainerCalendar">The calendar of the session's trainer.</param>
    /// <param name="cancellation">Why, when, and by whom; the session is judged at its instant.</param>
    /// <returns>Success, or the rule of the session or of the calendar that refused it.</returns>
    public static Result Cancel(TrainingSession trainingSession, TrainerCalendar trainerCalendar, SessionCancellation cancellation)
    {
        EnsureTheCalendarIsTheTrainers(trainingSession, trainerCalendar);
        ArgumentNullException.ThrowIfNull(cancellation);

        return trainingSession.Cancel(cancellation)
            .Bind(() => trainerCalendar.ReleaseSession(trainingSession.Id));
    }

    /// <summary>
    /// Agrees to a draft being discarded, and frees its trainer from every occurrence it held.
    /// </summary>
    /// <remarks>
    /// The removal of the draft itself is its repository's, once this has answered success.
    /// </remarks>
    /// <param name="trainingSession">The session.</param>
    /// <param name="trainerCalendar">The calendar of the session's trainer.</param>
    /// <returns>
    /// Success, or a refusal: the session is not a draft, has enrollment history, or the calendar
    /// refused to free the trainer.
    /// </returns>
    public static Result Discard(TrainingSession trainingSession, TrainerCalendar trainerCalendar)
    {
        EnsureTheCalendarIsTheTrainers(trainingSession, trainerCalendar);

        return trainingSession.Discard()
            .Bind(() => trainerCalendar.ReleaseSession(trainingSession.Id));
    }

    /// <summary>
    /// Answers the withdrawal of a session's training from its trainer, and frees the trainer of
    /// whatever the session will no longer deliver.
    /// </summary>
    /// <remarks>
    /// The session cannot refuse. A session with participants is kept and takes nobody new; a
    /// published one with nobody in it is canceled; a draft without enrollment history is discarded when the withdrawal is
    /// final, and its repository removes it (ADR 0118). Nothing refuses freeing the trainer today
    /// either, and its answer is chained all the same (ADR 0130).
    /// </remarks>
    /// <param name="trainingSession">The session.</param>
    /// <param name="trainerCalendar">The calendar of the session's trainer.</param>
    /// <param name="withdrawal">Whether the trainer may ever deliver the training again.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or the calendar's refusal to free the trainer, which nothing raises today.</returns>
    public static Result WithdrawTraining(
        TrainingSession trainingSession,
        TrainerCalendar trainerCalendar,
        TrainingWithdrawal withdrawal,
        DateTimeOffset now)
    {
        EnsureTheCalendarIsTheTrainers(trainingSession, trainerCalendar);
        ArgumentNullException.ThrowIfNull(withdrawal);

        return trainingSession.LoseItsTraining(withdrawal, now,
            () => trainerCalendar.ReleaseSession(trainingSession.Id));
    }

    /// <summary>
    /// Answers a session's trainer being taken away from it, and frees the calendar of what will no
    /// longer take place.
    /// </summary>
    /// <remarks>
    /// The session cannot refuse. Nobody is left to deliver it, so a published session is canceled
    /// whoever enrolled, unless it is already over; a draft without enrollment history is discarded when the trainer left for
    /// good, and kept, with its hours, when they are only suspended (ADR 0118). Nothing refuses
    /// freeing the trainer today either, and its answer is chained all the same (ADR 0130).
    /// </remarks>
    /// <param name="trainingSession">The session.</param>
    /// <param name="trainerCalendar">The calendar of the session's trainer.</param>
    /// <param name="withdrawal">Whether the trainer may ever deliver again.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or the calendar's refusal to free the trainer, which nothing raises today.</returns>
    public static Result WithdrawTrainer(
        TrainingSession trainingSession,
        TrainerCalendar trainerCalendar,
        TrainerWithdrawal withdrawal,
        DateTimeOffset now)
    {
        EnsureTheCalendarIsTheTrainers(trainingSession, trainerCalendar);
        ArgumentNullException.ThrowIfNull(withdrawal);

        return trainingSession.LoseItsTrainer(withdrawal, now, () => trainerCalendar.ReleaseSession(trainingSession.Id));
    }

    /// <summary>
    /// Holds a session to its minimum of participants once its enrollment has closed, and frees
    /// the calendar of a session that will not take place.
    /// </summary>
    /// <remarks>
    /// The session cannot refuse: a session below its minimum when its enrollment closes is
    /// canceled unless it has already begun, one that reached it is confirmed, and one that is
    /// not due is left as it is (ADR 0121, ADR 0123). Nothing refuses freeing the trainer today
    /// either, and its answer is chained all the same (ADR 0130).
    /// </remarks>
    /// <param name="trainingSession">The session.</param>
    /// <param name="trainerCalendar">The calendar of the session's trainer.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or the calendar's refusal to free the trainer, which nothing raises today.</returns>
    public static Result SettleEnrollment(TrainingSession trainingSession, TrainerCalendar trainerCalendar, DateTimeOffset now)
    {
        EnsureTheCalendarIsTheTrainers(trainingSession, trainerCalendar);

        return trainingSession.SettleEnrollment(now, () => trainerCalendar.ReleaseSession(trainingSession.Id));
    }

    /// <summary>Checks every affected journey before changing the delivery or announcing a new room.</summary>
    public static Result ChangeDelivery(
        TrainingSession trainingSession,
        TrainerCalendar trainerCalendar,
        DeliveryConfiguration delivery,
        DateTimeOffset now)
    {
        EnsureTheCalendarIsTheTrainers(trainingSession, trainerCalendar);
        ArgumentNullException.ThrowIfNull(delivery);

        return trainingSession.ChangeDelivery(delivery, now,
            () => trainerCalendar.ChangePlace(trainingSession.Id, id => AddressOf(trainingSession, delivery, id), now));
    }

    /// <summary>
    /// Holds one occurrence of a published session in another place, and checks the journeys of
    /// whoever teaches it (ADR 0195).
    /// </summary>
    /// <param name="trainingSession">The session.</param>
    /// <param name="assignedCalendar">The calendar of the trainer assigned to the occurrence.</param>
    /// <param name="occurrenceId">The occurrence that moves.</param>
    /// <param name="venue">Where it will be held.</param>
    /// <param name="reason">Why.</param>
    /// <param name="changedBy">The account confirming the move.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or the rule of the session or of the calendar that refused it.</returns>
    public static Result ChangeVenue(
        TrainingSession trainingSession,
        TrainerCalendar assignedCalendar,
        TrainingOccurrenceId occurrenceId,
        OccurrenceVenue venue,
        VenueChangeReason reason,
        UserId changedBy,
        DateTimeOffset now)
    {
        EnsureTheCalendarIsTheAssignedTrainers(trainingSession, assignedCalendar, occurrenceId);
        ArgumentNullException.ThrowIfNull(venue);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(changedBy);

        return trainingSession.ChangeVenue(occurrenceId, venue, reason, changedBy, now,
            () => assignedCalendar.ChangeOccurrencePlace(occurrenceId, venue.Location.Address, now));
    }

    // Where one occurrence takes its trainer under a delivery: the place it was moved to, or the
    // session's own (ADR 0195).
    private static PostalAddress? AddressOf(TrainingSession session, DeliveryConfiguration? delivery, TrainingOccurrenceId occurrenceId)
        => delivery?.At(session.Occurrences.FirstOrDefault(item => item.Id == occurrenceId)?.ReplacementVenue).Location?.Address;

    private static void EnsureTheCalendarIsTheAssignedTrainers(
        TrainingSession session, TrainerCalendar calendar, TrainingOccurrenceId occurrenceId)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentNullException.ThrowIfNull(occurrenceId);

        if (session.Occurrences.FirstOrDefault(item => item.Id == occurrenceId) is { } occurrence
            && calendar.Id != (occurrence.ReplacementTrainerId ?? session.TrainerId))
        {
            throw new ArgumentException("The calendar is not the one of the trainer assigned to this occurrence.", nameof(calendar));
        }
    }

    /// <summary>Checks the trainer's journeys and availability before offering a session.</summary>
    public static Task<Result> PublishAsync(
        TrainingSession trainingSession,
        TrainerCalendar trainerCalendar,
        ITrainingOffer trainingOffer,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        EnsureTheCalendarIsTheTrainers(trainingSession, trainerCalendar);

        return trainingSession.PublishAsync(trainingOffer, now,
            () => trainerCalendar.CheckPublication(trainingSession.Id, now), cancellationToken);
    }

    private static void EnsureTheCalendarIsTheTrainers(TrainingSession trainingSession, TrainerCalendar trainerCalendar)
    {
        ArgumentNullException.ThrowIfNull(trainingSession);
        ArgumentNullException.ThrowIfNull(trainerCalendar);

        if (trainerCalendar.Id != trainingSession.TrainerId)
        {
            throw new ArgumentException(
                "The calendar is not the one of the session's trainer: a session commits its own trainer and nobody else.",
                nameof(trainerCalendar));
        }
    }
}
