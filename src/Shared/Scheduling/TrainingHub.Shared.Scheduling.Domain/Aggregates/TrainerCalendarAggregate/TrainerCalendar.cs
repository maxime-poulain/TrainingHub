using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;

/// <summary>
/// Everything one trainer is committed to deliver, and the one place that can say a trainer is
/// never in two occurrences at once.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why an aggregate.</b> A session cannot see the other sessions of its trainer, so the rule
/// has no home there, and a query run before the write would let two requests both find the slot
/// free. Here the rule is an invariant of one consistency boundary: both requests change the same
/// calendar, its version moves, and the second one loses.
/// </para>
/// <para>
/// <b>One per trainer, identified by the trainer.</b> There is nothing else to find it
/// by, and a second calendar for the same trainer would defeat its purpose.
/// </para>
/// <para>
/// <b>It forgets the past.</b> A commitment that has ended can no longer conflict with anything,
/// so every write drops those first. The calendar stays the size of what is still ahead, and what
/// happened stays where it is kept anyway — on the sessions.
/// </para>
/// <para>
/// A slot is taken from the draft onward: a trainer preparing two sessions for the same morning
/// learns it while writing the second, not on the day one of them is published.
/// </para>
/// <para>
/// <b>It never changes alone.</b> A commitment exists because a session holds an occurrence, so
/// every behavior here is internal and is reached through
/// <see cref="TrainingSessionPlanningDomainService"/>, which changes a session and its trainer's
/// calendar as one (ADR 0117). Only opening an empty calendar is public.
/// </para>
/// </remarks>
public sealed class TrainerCalendar : AggregateRoot<TrainerId>
{
    private readonly List<CalendarCommitment> _commitments = [];

    /// <summary>
    /// What the trainer is committed to. Read-only: it changes only alongside a session, through
    /// <see cref="TrainingSessionPlanningDomainService"/>.
    /// </summary>
    public IReadOnlyCollection<CalendarCommitment> Commitments => _commitments.AsReadOnly();

    private TrainerCalendar(TrainerId id) : base(id)
    {
    }

    /// <summary>
    /// Opens the calendar of a trainer, empty.
    /// </summary>
    /// <param name="trainerId">The trainer.</param>
    /// <returns>The calendar.</returns>
    public static TrainerCalendar OpenFor(TrainerId trainerId)
    {
        ArgumentNullException.ThrowIfNull(trainerId);

        return new TrainerCalendar(trainerId);
    }

    /// <summary>
    /// Commits the trainer to an occurrence.
    /// </summary>
    /// <remarks>
    /// Reached through <see cref="TrainingSessionPlanningDomainService.PlanOccurrence"/>, once
    /// the session has accepted the occurrence and before it adds it (ADR 0117).
    /// </remarks>
    /// <param name="trainingSessionId">The session the occurrence belongs to.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="schedule">When it takes place.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal: the occurrence is already in the calendar, or the trainer is
    /// committed elsewhere during that time.
    /// </returns>
    internal Result Reserve(
        TrainingSessionId trainingSessionId,
        TrainingOccurrenceId trainingOccurrenceId,
        OccurrenceSchedule schedule,
        DateTimeOffset now)
    {
        var pending = new List<CalendarCommitment>();
        return CheckReservation(trainingSessionId, trainingOccurrenceId, schedule, now, pending)
            .Bind(() => ReserveAll(pending, now));
    }

    // Only the pending list changes here. A later refusal must leave even ended commitments intact.
    internal Result CheckReservation(
        TrainingSessionId sessionId,
        TrainingOccurrenceId occurrenceId,
        OccurrenceSchedule schedule,
        DateTimeOffset now,
        List<CalendarCommitment> pending)
    {
        if (_commitments.Exists(commitment => commitment.Schedule.EndsAt > now && commitment.TrainingOccurrenceId == occurrenceId))
        {
            return Result.Failure(TrainerCalendarErrorCodes.AlreadyReserved,
                "The calendar already holds a commitment for this occurrence.");
        }

        return CalendarAvailability.Check(_commitments, schedule)
            .Bind(() => CalendarCommitment.Create(sessionId, occurrenceId, schedule)
                .Match(commitment =>
                {
                    pending.Add(commitment);
                    return Result.Success();
                }, Result.Failure));
    }

    internal Result ReserveAll(IReadOnlyCollection<CalendarCommitment> pending, DateTimeOffset now)
    {
        ForgetWhatHasEnded(now);
        _commitments.AddRange(pending);
        return Result.Success();
    }

    /// <summary>
    /// Moves a commitment to the new schedule of its occurrence.
    /// </summary>
    /// <remarks>
    /// <para>
    /// One operation rather than a release followed by a reservation: a refusal leaves the
    /// trainer committed where they were, instead of committed nowhere.
    /// </para>
    /// <para>
    /// An occurrence whose old schedule is over may hold no commitment anymore, because the
    /// calendar forgets what has ended. A draft still holds such an occurrence until somebody moves
    /// it, so the move takes the new schedule as a fresh commitment rather than refusing a change
    /// the session allows. Reached through
    /// <see cref="TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule"/> and
    /// <see cref="TrainingSessionPlanningDomainService.RescheduleOccurrence"/> (ADR 0117).
    /// </para>
    /// </remarks>
    /// <param name="trainingSessionId">The session the occurrence belongs to.</param>
    /// <param name="trainingOccurrenceId">The occurrence that moves.</param>
    /// <param name="newSchedule">When it will take place instead.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal when the trainer is committed elsewhere during the new time.
    /// </returns>
    internal Result Move(
        TrainingSessionId trainingSessionId,
        TrainingOccurrenceId trainingOccurrenceId,
        OccurrenceSchedule newSchedule,
        DateTimeOffset now)
    {
        var current = _commitments.Find(commitment => commitment.TrainingOccurrenceId == trainingOccurrenceId);
        return CalendarAvailability.Check(_commitments, newSchedule, trainingOccurrenceId)
            .Bind(() => Commit(trainingSessionId, trainingOccurrenceId, newSchedule))
            .Tap(() =>
            {
                ForgetWhatHasEnded(now);
                if (current is not null)
                {
                    _commitments.Remove(current);
                }
            });
    }

    /// <summary>
    /// Frees the trainer from an occurrence that was removed from its session.
    /// </summary>
    /// <remarks>
    /// Nothing refuses it today, for the reason nothing refuses <see cref="ReleaseSession"/>: an
    /// occurrence that is over holds nothing here anymore, and giving back nothing is not a
    /// failure. Reached through <see cref="TrainingSessionPlanningDomainService.RemoveOccurrence"/>
    /// (ADR 0117), which chains on its answer like on any other (ADR 0130).
    /// </remarks>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <returns>Success: nothing refuses a release today.</returns>
    internal Result Release(TrainingOccurrenceId trainingOccurrenceId)
    {
        _commitments.RemoveAll(commitment => commitment.TrainingOccurrenceId == trainingOccurrenceId);

        return Result.Success();
    }

    /// <summary>
    /// Frees the trainer from every occurrence of a session that was canceled or discarded.
    /// </summary>
    /// <remarks>
    /// Nothing refuses it today: a session whose occurrences have all ended holds nothing here
    /// anymore, and giving back nothing is not a failure. Reached through
    /// <see cref="TrainingSessionPlanningDomainService.Cancel"/> and
    /// <see cref="TrainingSessionPlanningDomainService.Discard"/> (ADR 0117), and through
    /// <see cref="TrainingSessionPlanningDomainService.WithdrawTraining"/>,
    /// <see cref="TrainingSessionPlanningDomainService.WithdrawTrainer"/> (ADR 0118) and
    /// <see cref="TrainingSessionPlanningDomainService.SettleEnrollment"/> (ADR 0121); each chains on
    /// its answer (ADR 0130).
    /// </remarks>
    /// <param name="trainingSessionId">The session.</param>
    /// <returns>Success: nothing refuses a release today.</returns>
    internal Result ReleaseSession(TrainingSessionId trainingSessionId)
    {
        _commitments.RemoveAll(commitment => commitment.TrainingSessionId == trainingSessionId);

        return Result.Success();
    }

    private Result Commit(
        TrainingSessionId trainingSessionId,
        TrainingOccurrenceId trainingOccurrenceId,
        OccurrenceSchedule schedule)
        => CalendarCommitment.Create(trainingSessionId, trainingOccurrenceId, schedule)
            .Match(
                commitment =>
                {
                    _commitments.Add(commitment);

                    return Result.Success();
                },
                Result.Failure);

    private void ForgetWhatHasEnded(DateTimeOffset now)
        => _commitments.RemoveAll(commitment => commitment.Schedule.EndsAt <= now);
}
