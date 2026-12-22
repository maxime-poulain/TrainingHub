using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

// The places taken by participants of other sessions, who come for one occurrence (ADR 0200).
public sealed partial class TrainingSession
{
    // A guest takes a place for one occurrence and is no participant of the session. The occurrence's
    // own count therefore says something even while the session counts nobody.
    private bool HostsAGuest => Occupancy.Equals(SeatOccupancy.Empty)
        && _occurrences.Exists(occurrence => !occurrence.Occupancy.Equals(SeatOccupancy.Empty));

    /// <summary>Whether one occurrence may still welcome a participant of another session.</summary>
    /// <param name="occurrenceId">The occurrence.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>The occurrence, or a refusal: the session is not published, or the occurrence is unknown, undated, awaiting a trainer or begun.</returns>
    internal Result<TrainingOccurrence> FindForAGuest(TrainingOccurrenceId occurrenceId, DateTimeOffset now)
        => EnsurePublished().Match(
            () =>
            {
                if (_occurrences.Find(candidate => candidate.Id == occurrenceId) is not { } occurrence)
                {
                    return Result<TrainingOccurrence>.Failure(TrainingSessionErrorCodes.UnknownOccurrence,
                        "This session has no such occurrence.");
                }

                if (occurrence.NeedsReplacement)
                {
                    return Result<TrainingOccurrence>.Failure(TrainingSessionErrorCodes.InvalidReplacement,
                        "This occurrence awaits a trainer or a new date.");
                }

                return occurrence.FirstStart > now
                    ? Result<TrainingOccurrence>.Success(occurrence)
                    : Result<TrainingOccurrence>.Failure(TrainingSessionErrorCodes.OccurrenceStarted, "This occurrence has started.");
            },
            Result<TrainingOccurrence>.Failure);

    /// <summary>
    /// Whether a guest would find a place, whichever seat they choose: always remotely, and in the room
    /// once the seats kept for the waiting list are set aside.
    /// </summary>
    /// <param name="occurrence">One of this session's occurrences.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or the refusal of a full room.</returns>
    internal Result EnsureAGuestFindsAPlace(TrainingOccurrence occurrence, DateTimeOffset now)
        => Delivery?.Offers(DeliveryChoice.Remote) == true
            ? Result.Success()
            : EnsureTheRoomSeats(occurrence, DeliveryChoice.Onsite, now);

    /// <summary>
    /// Takes a place for one occurrence, and for nothing else: the session's number of participants, its
    /// minimum and its price are untouched.
    /// </summary>
    /// <param name="occurrence">One of this session's occurrences, found by <see cref="FindForAGuest"/>.</param>
    /// <param name="choice">The kind of seat asked for.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal: no such seat is offered, or the room is full once reservations are counted.</returns>
    internal Result SeatAGuest(TrainingOccurrence occurrence, DeliveryChoice choice, DateTimeOffset now)
        => EnsureTheSeatIsOffered(choice)
            .Bind(() => EnsureTheRoomSeats(occurrence, choice, now))
            .Tap(() => occurrence.TakeSeat(choice));
}
