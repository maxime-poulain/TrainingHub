using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>
/// The exceptional move of one occurrence to another place (ADR 0195).
/// </summary>
public sealed partial class TrainingSession
{
    /// <summary>
    /// Holds one occurrence of a published session in another place.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The session's own place stays frozen by the first enrollment, and so does its mode. This
    /// departs from it for a single occurrence, when the promised room cannot be used: the other
    /// occurrences, the price, the remote room and every seat are left as they are.
    /// </para>
    /// <para>
    /// The new room seats everybody already expected in it that day, seats on offer to the waiting
    /// list included. No notice is owed: a burst pipe gives none. Reached through
    /// <see cref="TrainingSessionPlanningDomainService"/>, which checks the journeys of whoever
    /// teaches the occurrence.
    /// </para>
    /// </remarks>
    /// <param name="occurrenceId">The occurrence that moves.</param>
    /// <param name="venue">Where it will be held.</param>
    /// <param name="reason">Why.</param>
    /// <param name="changedBy">The account confirming the move.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="moveTheTrainer">The same move asked of the assigned trainer's calendar.</param>
    /// <returns>Success, or the rule that refused the move.</returns>
    internal Result ChangeVenue(
        TrainingOccurrenceId occurrenceId,
        OccurrenceVenue venue,
        VenueChangeReason reason,
        UserId changedBy,
        DateTimeOffset now,
        Func<Result> moveTheTrainer)
    {
        var publishedResult = EnsurePublished();
        var occurrence = _occurrences.Find(item => item.Id == occurrenceId);
        if (occurrence is null)
        {
            return publishedResult.Bind(UnknownOccurrence);
        }

        if (DeliveryOf(occurrence) is not { Location: { } location, OnsiteCapacity: { } capacity })
        {
            return publishedResult.Bind(() => Result.Failure(TrainingSessionErrorCodes.NoVenueToChange,
                "This session is remote and has no place to change."));
        }

        return publishedResult
            .Bind(() => EnsureTheVenueMayStillChange(occurrence, now))
            .Bind(() => EnsureTheVenueSeats(occurrence, venue, now))
            .Bind(() => OccurrenceVenue.Create(location, capacity)
                .Bind(previous => VenueChange.Create(previous, venue, reason, changedBy, now))
                .Match(
                    change => moveTheTrainer().Tap(() =>
                    {
                        occurrence.ChangeVenue(change);
                        AddDomainEvent(new TrainingOccurrenceVenueChangedDomainEvent(Id, TrainingId, occurrence.Id, TrainerId,
                            occurrence.ReplacementTrainerId ?? TrainerId, change));
                        AdvanceWaitingList(now);
                    }),
                    Result.Failure));
    }

    // How one occurrence is delivered: as the session is, or in the place it was moved to.
    private DeliveryConfiguration? DeliveryOf(TrainingOccurrence occurrence) => Delivery?.At(occurrence.ReplacementVenue);

    private static Result EnsureTheVenueMayStillChange(TrainingOccurrence occurrence, DateTimeOffset now)
    {
        // Nobody can check a journey or a room without knowing when the class takes place.
        if (occurrence.AwaitsNewDate)
        {
            return Result.Failure(TrainingSessionErrorCodes.OccurrenceAwaitsNewDate,
                "This class awaits a new date. Set the date before changing the place.");
        }

        return occurrence.FirstStart <= now
            ? Result.Failure(TrainingSessionErrorCodes.VenueChangeTooLate,
                "This class has begun and can no longer move to another place.")
            : Result.Success();
    }

    private Result EnsureTheVenueSeats(TrainingOccurrence occurrence, OccurrenceVenue venue, DateTimeOffset now)
    {
        if (venue.Capacity.Seats < occurrence.Occupancy.Onsite + ReservedOnsite(now))
        {
            return CapacityBelowOccupancy();
        }

        // Before enrollment is settled, a room too small would put the minimum out of reach.
        if (!EnrollmentSettled && MinimumParticipants is not null && Delivery?.At(venue).CanSeat(MinimumParticipants.Count) == false)
        {
            return MinimumAboveCapacity();
        }

        return ShrinksBelowTheMinimum(occurrence, Delivery!.At(venue)) ? GuestsAboveTheMinimum() : Result.Success();
    }

    private static Result CapacityBelowOccupancy()
        => Result.Failure(TrainingSessionErrorCodes.CapacityBelowOccupancy,
            "The room's capacity cannot fall below the seats already taken or held in it.");

    private static Result MinimumAboveCapacity()
        => Result.Failure(TrainingSessionErrorCodes.MinimumAboveCapacity,
            "The session would seat fewer participants than its minimum.");
}
