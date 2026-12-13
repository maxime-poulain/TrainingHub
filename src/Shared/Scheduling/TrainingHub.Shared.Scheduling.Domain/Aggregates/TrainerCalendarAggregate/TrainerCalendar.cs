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
/// <b>One per trainer, identified by the trainer's account.</b> There is nothing else to find it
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
/// </remarks>
public sealed class TrainerCalendar : AggregateRoot<UserId>
{
    private readonly List<CalendarCommitment> _commitments = [];

    /// <summary>
    /// What the trainer is committed to. Read-only: a caller changes it through a behavior method
    /// or not at all.
    /// </summary>
    public IReadOnlyCollection<CalendarCommitment> Commitments => _commitments.AsReadOnly();

    private TrainerCalendar(UserId id) : base(id)
    {
    }

    /// <summary>
    /// Opens the calendar of a trainer, empty.
    /// </summary>
    /// <param name="trainerId">The account of the trainer.</param>
    /// <returns>The calendar.</returns>
    public static TrainerCalendar OpenFor(UserId trainerId)
    {
        ArgumentNullException.ThrowIfNull(trainerId);

        return new TrainerCalendar(trainerId);
    }

    /// <summary>
    /// Commits the trainer to an occurrence.
    /// </summary>
    /// <param name="trainingSessionId">The session the occurrence belongs to.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="schedule">When it takes place.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal: the occurrence is already in the calendar, or the trainer is
    /// committed elsewhere during that time.
    /// </returns>
    public Result Reserve(
        TrainingSessionId trainingSessionId,
        TrainingOccurrenceId trainingOccurrenceId,
        OccurrenceSchedule schedule,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionId);
        ArgumentNullException.ThrowIfNull(trainingOccurrenceId);
        ArgumentNullException.ThrowIfNull(schedule);

        ForgetWhatHasEnded(now);

        if (_commitments.Exists(commitment => commitment.TrainingOccurrenceId == trainingOccurrenceId))
        {
            return Result.Failure(TrainerCalendarErrorCodes.AlreadyReserved,
                "The calendar already holds a commitment for this occurrence.");
        }

        if (_commitments.Exists(commitment => commitment.Schedule.Overlaps(schedule)))
        {
            return Overlap();
        }

        return Commit(trainingSessionId, trainingOccurrenceId, schedule);
    }

    /// <summary>
    /// Moves a commitment to the new schedule of its occurrence.
    /// </summary>
    /// <remarks>
    /// One operation rather than a release followed by a reservation: a refusal leaves the
    /// trainer committed where they were, instead of committed nowhere.
    /// </remarks>
    /// <param name="trainingOccurrenceId">The occurrence that moves.</param>
    /// <param name="newSchedule">When it will take place instead.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal: the calendar holds no such commitment, or the trainer is committed
    /// elsewhere during the new time.
    /// </returns>
    public Result Move(TrainingOccurrenceId trainingOccurrenceId, OccurrenceSchedule newSchedule, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(trainingOccurrenceId);
        ArgumentNullException.ThrowIfNull(newSchedule);

        ForgetWhatHasEnded(now);

        var current = _commitments.Find(commitment => commitment.TrainingOccurrenceId == trainingOccurrenceId);
        if (current is null)
        {
            return UnknownCommitment();
        }

        if (_commitments.Exists(commitment => commitment != current && commitment.Schedule.Overlaps(newSchedule)))
        {
            return Overlap();
        }

        return Commit(current.TrainingSessionId, trainingOccurrenceId, newSchedule)
            .Tap(() => _commitments.Remove(current));
    }

    /// <summary>
    /// Frees the trainer from an occurrence that was removed from its session.
    /// </summary>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <returns>Success, or a refusal when the calendar holds no such commitment.</returns>
    public Result Release(TrainingOccurrenceId trainingOccurrenceId)
    {
        ArgumentNullException.ThrowIfNull(trainingOccurrenceId);

        var current = _commitments.Find(commitment => commitment.TrainingOccurrenceId == trainingOccurrenceId);
        if (current is null)
        {
            return UnknownCommitment();
        }

        _commitments.Remove(current);

        return Result.Success();
    }

    /// <summary>
    /// Frees the trainer from every occurrence of a session that was canceled or discarded.
    /// </summary>
    /// <remarks>
    /// It cannot refuse: a session whose occurrences have all ended holds nothing here anymore,
    /// and giving back nothing is not a failure.
    /// </remarks>
    /// <param name="trainingSessionId">The session.</param>
    public void ReleaseSession(TrainingSessionId trainingSessionId)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionId);

        _commitments.RemoveAll(commitment => commitment.TrainingSessionId == trainingSessionId);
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

    private static Result Overlap()
        => Result.Failure(TrainerCalendarErrorCodes.Overlap,
            "The trainer is already committed to another occurrence during that time.");

    private static Result UnknownCommitment()
        => Result.Failure(TrainerCalendarErrorCodes.UnknownCommitment,
            "The calendar holds no commitment for this occurrence.");
}
