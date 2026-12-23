using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

// The places taken by participants of other sessions, who come for one occurrence (ADR 0200), and
// held for them from the proposal on (ADR 0211).
public sealed partial class TrainingSession
{
    // A guest takes a place for one occurrence and is no participant of the session. The occurrence's
    // own count therefore says something even while the session counts nobody.
    private bool HostsAGuest => Occupancy.Equals(SeatOccupancy.Empty)
        && _occurrences.Exists(occurrence => !occurrence.Occupancy.Equals(OccurrenceOccupancy.Empty));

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
    /// The seat to hold for a guest: one in the room while it has a place left once those kept for the
    /// waiting list are set aside, and otherwise a remote one where the session offers it.
    /// </summary>
    /// <param name="occurrence">One of this session's occurrences.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>The kind of seat to ask for, which <see cref="SeatAGuest"/> may still refuse.</returns>
    internal DeliveryChoice SeatForAGuest(TrainingOccurrence occurrence, DateTimeOffset now)
        => Delivery?.Offers(DeliveryChoice.Remote) == true && !TheRoomHasAPlace(occurrence, now)
            ? DeliveryChoice.Remote
            : DeliveryChoice.Onsite;

    /// <summary>
    /// Takes a place for one occurrence, and for nothing else: the session's number of participants, its
    /// minimum and its price are untouched.
    /// </summary>
    /// <param name="occurrence">One of this session's occurrences, found by <see cref="FindForAGuest"/>.</param>
    /// <param name="choice">The kind of seat asked for.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal: no such seat is offered, the room is full once reservations are counted, or
    /// the places the guests leave would no longer reach the minimum.
    /// </returns>
    internal Result SeatAGuest(TrainingOccurrence occurrence, DeliveryChoice choice, DateTimeOffset now)
        => EnsureAGuestMaySit(occurrence, choice, now).Tap(() => occurrence.SeatAGuest(choice));

    /// <summary>Moves a guest to the other kind of seat, and gives the one they leave to the waiting list first.</summary>
    /// <param name="occurrence">One of this session's occurrences.</param>
    /// <param name="from">The kind of seat held for them.</param>
    /// <param name="to">The kind of seat they choose.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, also when they keep their seat, or what <see cref="SeatAGuest"/> refuses.</returns>
    internal Result MoveAGuest(TrainingOccurrence occurrence, DeliveryChoice from, DeliveryChoice to, DateTimeOffset now)
        => from == to
            ? Result.Success()
            : EnsureAGuestIsSeated(occurrence, from)
                .Bind(() => EnsureAGuestMaySit(occurrence, to, now))
                .Tap(() =>
                {
                    occurrence.ReleaseAGuest(from);
                    occurrence.SeatAGuest(to);
                    AdvanceWaitingList(now);
                });

    /// <summary>Gives a guest's place back, to the waiting list first.</summary>
    /// <param name="occurrenceId">The occurrence.</param>
    /// <param name="choice">The kind of seat held for them.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal: the session is not published, or no guest holds such a seat.</returns>
    internal Result ReleaseAGuest(TrainingOccurrenceId occurrenceId, DeliveryChoice choice, DateTimeOffset now)
    {
        var publishedResult = EnsurePublished();

        return _occurrences.Find(day => day.Id == occurrenceId) is { } occurrence
            ? publishedResult.Bind(() => EnsureAGuestIsSeated(occurrence, choice)).Tap(() =>
            {
                occurrence.ReleaseAGuest(choice);
                AdvanceWaitingList(now);
            })
            : publishedResult.Bind(UnknownOccurrence);
    }

    /// <summary>
    /// Seats somebody who enrolls in place of the guest they were to be here, so that they never compete with a
    /// place held for them. Refused, the seat leaves every place as it was, and nobody is offered one meanwhile.
    /// </summary>
    /// <param name="held">The places held for them, each in one of this session's occurrences.</param>
    /// <param name="takeTheSeat">Takes the seat, or refuses it and changes nothing.</param>
    /// <returns>What <paramref name="takeTheSeat"/> answered.</returns>
    internal static Result SeatInPlaceOfTheirHolds(
        IReadOnlyList<(TrainingOccurrence Occurrence, DeliveryChoice Seat)> held, Func<Result> takeTheSeat)
    {
        foreach (var (occurrence, seat) in held)
        {
            occurrence.ReleaseAGuest(seat);
        }

        return takeTheSeat().Match(
            Result.Success,
            errors =>
            {
                foreach (var (occurrence, seat) in held)
                {
                    occurrence.SeatAGuest(seat);
                }

                return Result.Failure(errors);
            });
    }

    // A guest may not come before everybody can enroll, the waiting list being served first (ENR-104).
    internal Result EnsureEnrollmentHasOpened(DateTimeOffset now)
        => EnrollmentPeriod?.HasOpenedAt(now) == true
            ? Result.Success()
            : Result.Failure(TrainingSessionErrorCodes.EnrollmentNotOpen, "Enrollment has not opened yet.");

    /// <summary>
    /// Whether an occurrence had a date and a trainer at an instant already past, whatever became of it since.
    /// </summary>
    /// <param name="occurrenceId">The occurrence, canceled since or not.</param>
    /// <param name="instant">The instant.</param>
    /// <returns><see langword="true"/> when a guest could have confirmed it until then.</returns>
    internal bool CouldWelcomeAt(TrainingOccurrenceId occurrenceId, DateTimeOffset instant)
    {
        if (_occurrences.Find(day => day.Id == occurrenceId) is { } occurrence)
        {
            var movedSince = occurrence.Reschedules.FirstOrDefault(move => move.RescheduledAt >= instant);

            return movedSince is not null
                ? WasStillOn(movedSince.PostponedAt, movedSince.PreviousSchedule, instant)
                : occurrence.PostponedAt is null
                    ? !occurrence.NeedsReplacement
                    : WasStillOn(occurrence.PostponedAt, occurrence.Schedule, instant);
        }

        return _canceledOccurrences.Find(day => day.TrainingOccurrenceId == occurrenceId) is not { } calledOff
               || WasStillOn(calledOff.PostponedAt, calledOff.Schedule, instant);
    }

    /// <summary>Whether an occurrence has a date and a trainer now, so that a guest who gives it up does so by choice.</summary>
    /// <param name="occurrenceId">The occurrence.</param>
    /// <returns><see langword="false"/> while it awaits a new date or a trainer, or once it is gone.</returns>
    internal bool IsReadyToBeTaught(TrainingOccurrenceId occurrenceId)
        => _occurrences.Find(day => day.Id == occurrenceId) is { NeedsReplacement: false };

    // Nobody may call a class off once it was due to start. A postponement dated from then on comes from
    // the worker, which found no trainer at the start (SES-35), so the class was lost already.
    private static bool WasStillOn(DateTimeOffset? postponedAt, OccurrenceSchedule schedule, DateTimeOffset instant)
        => postponedAt is not { } calledOff || (calledOff >= instant && calledOff < schedule.StartsAt);

    private Result EnsureAGuestMaySit(TrainingOccurrence occurrence, DeliveryChoice choice, DateTimeOffset now)
        => EnsureTheSeatIsOffered(choice)
            .Bind(() => EnsureTheRoomSeats(occurrence, choice, now))
            .Bind(() => GuestsLeaveTheMinimum(MinimumParticipants, DeliveryOf(occurrence), occurrence.Occupancy.WithAGuest(choice))
                ? Result.Success()
                : GuestsAboveTheMinimum());

    // A guest is no participant, so the places guests keep in a room alone are lost to the minimum. How
    // many people are enrolled plays no part (ENR-101). Once enrollment is settled, the minimum decides
    // nothing any more (ADR 0121).
    private bool GuestsLeaveTheMinimum(MinimumParticipants? minimum, DeliveryConfiguration? delivery, OccurrenceOccupancy occupancy)
        => EnrollmentSettled || minimum is null || delivery is null || delivery.CanSeat(minimum.Count + occupancy.OnsiteGuests);

    // A room that keeps its size, or grows, refuses nothing because of the guests it already has.
    private bool ShrinksBelowTheMinimum(TrainingOccurrence occurrence, DeliveryConfiguration delivery)
        => delivery.OnsiteCapacity?.Seats < DeliveryOf(occurrence)?.OnsiteCapacity?.Seats
           && !GuestsLeaveTheMinimum(MinimumParticipants, delivery, occurrence.Occupancy);

    private static Result GuestsAboveTheMinimum()
        => Result.Failure(TrainingSessionErrorCodes.GuestsLeaveTooFewSeats,
            "The places held for make-up classes would leave fewer seats than the minimum of participants.");

    private static Result EnsureAGuestIsSeated(TrainingOccurrence occurrence, DeliveryChoice choice)
        => occurrence.Occupancy.HasAGuest(choice)
            ? Result.Success()
            : Result.Failure(TrainingSessionErrorCodes.NoSeatToRelease, "No guest holds a seat of that kind for that occurrence.");
}
