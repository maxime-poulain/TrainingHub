using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;

/// <summary>One trainer's commitments and private periods of unavailability.</summary>
/// <remarks>
/// Commitments change alongside their occurrences through <see cref="TrainingSessionPlanningDomainService"/>.
/// A declaration changes the calendar alone. Both kinds of write contend for the same version.
/// </remarks>
public sealed class TrainerCalendar : AggregateRoot<TrainerId>
{
    /// <summary>The minimum free time needed to reach another physical address.</summary>
    public static readonly TimeSpan TravelTime = TimeSpan.FromMinutes(60);

    private readonly List<CalendarCommitment> _commitments = [];
    private readonly List<Unavailability> _unavailabilities = [];

    /// <summary>Occurrences reserving the trainer's time, including those still relevant for travel.</summary>
    public IReadOnlyCollection<CalendarCommitment> Commitments => _commitments.AsReadOnly();

    /// <summary>The trainer's private declarations.</summary>
    public IReadOnlyCollection<Unavailability> Unavailabilities => _unavailabilities.AsReadOnly();

    private TrainerCalendar(TrainerId id) : base(id)
    {
    }

    /// <summary>Opens the calendar of a trainer, empty.</summary>
    public static TrainerCalendar OpenFor(TrainerId trainerId)
    {
        ArgumentNullException.ThrowIfNull(trainerId);

        return new TrainerCalendar(trainerId);
    }

    /// <summary>Blocks new bookings. Existing commitments remain until the trainer moves them.</summary>
    public Result DeclareUnavailability(Unavailability interval, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(interval);

        if (interval.EndsAt <= now)
        {
            return Result.Failure(TrainerCalendarErrorCodes.InvalidUnavailability,
                "Unavailability must end in the future.");
        }

        if (_unavailabilities.Exists(current => current.Id == interval.Id))
        {
            return Result.Failure(ErrorCodes.ConcurrencyConflict, "This declaration already exists.");
        }

        ForgetPastDeclarations(now);
        _unavailabilities.Add(interval);
        return Result.Success();
    }

    /// <summary>Replaces the interval of one of this trainer's declarations.</summary>
    public Result ChangeUnavailability(Unavailability interval, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(interval);

        if (interval.EndsAt <= now)
        {
            return Result.Failure(TrainerCalendarErrorCodes.InvalidUnavailability,
                "Unavailability must end in the future.");
        }

        var index = _unavailabilities.FindIndex(current => current.Id == interval.Id);
        if (index < 0)
        {
            return UnknownDeclaration();
        }

        _unavailabilities[index] = interval;
        ForgetPastDeclarations(now);
        return Result.Success();
    }

    /// <summary>Removes a block without changing any occurrence.</summary>
    public Result RemoveUnavailability(UnavailabilityId id, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(id);

        if (_unavailabilities.RemoveAll(current => current.Id == id) == 0)
        {
            return UnknownDeclaration();
        }

        ForgetPastDeclarations(now);
        return Result.Success();
    }

    /// <summary>Erases every private declaration when this trainer leaves the catalog.</summary>
    public Result EraseUnavailabilities()
    {
        _unavailabilities.Clear();
        return Result.Success();
    }

    private void ForgetPastDeclarations(DateTimeOffset now)
    {
        _unavailabilities.RemoveAll(interval => interval.EndsAt <= now);
    }

    private static Result UnknownDeclaration()
        => Result.Failure(ErrorCodes.NotFound, "This declaration of unavailability was not found.");

    // Keep the checked commitments local to the pending selection until all rows pass.
    internal Result CheckReservation(
        TrainingSessionId sessionId,
        TrainingOccurrenceId occurrenceId,
        OccurrenceSchedule schedule,
        PostalAddress? address,
        List<CalendarCommitment> pending)
        => CalendarAvailability.Check(_commitments, _unavailabilities, schedule, address)
            .Bind(() => CalendarCommitment.Create(sessionId, occurrenceId, schedule, address)
                .Match(commitment =>
                {
                    pending.Add(commitment);
                    return Result.Success();
                }, Result.Failure));

    internal Result ReserveAll(List<CalendarCommitment> pending, DateTimeOffset now)
    {
        // Several remote occurrences can jointly consume the time needed for one trip.
        var ids = pending.Select(item => item.TrainingOccurrenceId).ToHashSet();
        return Accept(_commitments.Concat(pending), item => ids.Contains(item.TrainingOccurrenceId), now);
    }

    internal Result Reserve(
        TrainingSessionId sessionId,
        TrainingOccurrenceId occurrenceId,
        OccurrenceSchedule schedule,
        PostalAddress? address,
        DateTimeOffset now)
    {
        if (_commitments.Exists(commitment => commitment.TrainingOccurrenceId == occurrenceId))
        {
            return Result.Failure(TrainerCalendarErrorCodes.AlreadyReserved,
                "The calendar already holds a commitment for this occurrence.");
        }

        return Move(sessionId, occurrenceId, schedule, address, now);
    }

    // A draft's expired commitment may have been pruned. A move then reserves the new hours afresh.
    internal Result Move(
        TrainingSessionId sessionId,
        TrainingOccurrenceId occurrenceId,
        OccurrenceSchedule schedule,
        PostalAddress? address,
        DateTimeOffset now)
    {
        if (_commitments.Exists(commitment =>
                commitment.TrainingOccurrenceId != occurrenceId && commitment.Schedule.Overlaps(schedule)))
        {
            return Result.Failure(TrainerCalendarErrorCodes.Overlap,
                "The trainer is already committed to another occurrence during that time.");
        }

        if (_unavailabilities.Exists(interval => interval.Overlaps(schedule)))
        {
            return Unavailable();
        }

        return CalendarCommitment.Create(sessionId, occurrenceId, schedule, address)
            .Match(
                candidate => Accept(
                    _commitments.Where(current => current.TrainingOccurrenceId != occurrenceId).Append(candidate),
                    commitment => commitment.TrainingOccurrenceId == occurrenceId, now),
                Result.Failure);
    }

    internal Result ChangePlace(TrainingSessionId sessionId, Func<TrainingOccurrenceId, PostalAddress?> addressOf, DateTimeOffset now)
    {
        var proposed = _commitments.ConvertAll(commitment =>
            commitment.TrainingSessionId == sessionId && commitment.Schedule.EndsAt > now
                ? commitment.At(addressOf(commitment.TrainingOccurrenceId))
                : commitment);

        return Accept(proposed, commitment => commitment.TrainingSessionId == sessionId, now);
    }

    /// <summary>
    /// Moves a single occurrence to another place, and leaves the hours it holds alone (ADR 0195).
    /// </summary>
    /// <remarks>
    /// An occurrence whose substitute left holds no hours here. It changes nothing then, and the
    /// colleague who takes it over is judged on the new place.
    /// </remarks>
    /// <param name="occurrenceId">The occurrence.</param>
    /// <param name="address">Where it will be held.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal when a journey becomes too short.</returns>
    internal Result ChangeOccurrencePlace(TrainingOccurrenceId occurrenceId, PostalAddress address, DateTimeOffset now)
        => Accept(
            _commitments.ConvertAll(commitment => commitment.TrainingOccurrenceId == occurrenceId ? commitment.At(address) : commitment),
            commitment => commitment.TrainingOccurrenceId == occurrenceId, now);

    internal Result CheckPublication(TrainingSessionId sessionId, DateTimeOffset now)
    {
        if (_commitments.Exists(commitment => commitment.TrainingSessionId == sessionId
                && _unavailabilities.Exists(interval => interval.Overlaps(commitment.Schedule))))
        {
            return Unavailable();
        }

        return Accept(_commitments, commitment => commitment.TrainingSessionId == sessionId, now);
    }

    private static Result Unavailable()
        => Result.Failure(TrainerCalendarErrorCodes.Unavailable, "The trainer is unavailable during this occurrence.");

    // Only judge journeys touched by this change. A preexisting conflict elsewhere on a migrated
    // calendar must not prevent a trainer from correcting the schedule one occurrence at a time.
    private Result Accept(
        IEnumerable<CalendarCommitment> proposed,
        Func<CalendarCommitment, bool> affected,
        DateTimeOffset now)
    {
        var timeline = proposed.OrderBy(commitment => commitment.Schedule.StartsAt).ToList();
        var travelResult = CalendarAvailability.CheckJourneys(
            timeline.Select(item => (item.Schedule, item.Address, affected(item))), now);
        return travelResult.Tap(() => Commit(timeline, now));
    }

    private void Commit(List<CalendarCommitment> timeline, DateTimeOffset now)
    {
        ForgetPastJourneys(timeline, now);
        ForgetPastDeclarations(now);
        _commitments.Clear();
        _commitments.AddRange(timeline);
    }

    // Retain the last place and any intervening online teaching while the trip still matters.
    private static void ForgetPastJourneys(List<CalendarCommitment> timeline, DateTimeOffset now)
    {
        var firstToKeep = timeline.FindLastIndex(item => item.Schedule.EndsAt <= now) + 1;
        var freeUntil = firstToKeep < timeline.Count && timeline[firstToKeep].Schedule.StartsAt < now
            ? timeline[firstToKeep].Schedule.StartsAt
            : now;
        var free = TimeSpan.Zero;
        for (var index = firstToKeep - 1; index >= 0; index--)
        {
            var item = timeline[index];
            free += freeUntil - item.Schedule.EndsAt;
            if (free >= TravelTime)
            {
                break;
            }

            if (item.Address is not null)
            {
                firstToKeep = index;
                break;
            }

            freeUntil = item.Schedule.StartsAt;
        }

        timeline.RemoveRange(0, firstToKeep);
    }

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
}
