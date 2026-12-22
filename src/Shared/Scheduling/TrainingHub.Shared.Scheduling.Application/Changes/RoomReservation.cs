using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>The proposed room and dates to check before changing a session or its trainer's calendar.</summary>
public sealed class RoomReservation
{
    private readonly Func<TrainingSession, RoomCode?> _room;
    private readonly Func<TrainingSession, IEnumerable<OccurrenceSchedule>> _dates;

    private RoomReservation(Func<TrainingSession, RoomCode?> room, Func<TrainingSession, IEnumerable<OccurrenceSchedule>> dates)
    {
        _room = room;
        _dates = dates;
    }

    /// <summary>Publication books every dated occurrence together.</summary>
    internal static RoomReservation Publication { get; } = new(session => session.Delivery?.Location?.RoomCode, Dated);

    /// <summary>A new delivery must accommodate all existing dates.</summary>
    public static RoomReservation ForDelivery(Result<DeliveryConfiguration> deliveryResult)
    {
        ArgumentNullException.ThrowIfNull(deliveryResult);
        return new RoomReservation(
            session => session.Status == TrainingSessionStatus.Published
                ? deliveryResult.Match(delivery => delivery.Location?.RoomCode, _ => null)
                : null, AtTheUsualPlace);
    }

    /// <summary>One new date on a published session, in the room that occurrence is held in.</summary>
    /// <param name="schedule">The date to book.</param>
    /// <param name="occurrenceId">The occurrence it is for, or <see langword="null"/> for one yet to be planned.</param>
    public static RoomReservation ForDate(OccurrenceSchedule schedule, TrainingOccurrenceId? occurrenceId = null)
        => new(session => session.Status == TrainingSessionStatus.Published
            ? RoomOf(session, session.Occurrences.FirstOrDefault(day => day.Id == occurrenceId))
            : null, _ => [schedule]);

    /// <summary>Check all valid dates together before the trainer confirms a selection.</summary>
    public static RoomReservation ForSelection(IReadOnlyList<Result<OccurrenceSchedule>> schedules)
    {
        ArgumentNullException.ThrowIfNull(schedules);
        return new RoomReservation(PublishedRoom,
            _ => schedules.Select(result => result.Match<OccurrenceSchedule?>(schedule => schedule, _ => null)).OfType<OccurrenceSchedule>());
    }

    private static RoomCode? PublishedRoom(TrainingSession session)
        => session.Status == TrainingSessionStatus.Published ? session.Delivery?.Location?.RoomCode : null;

    private static IEnumerable<OccurrenceSchedule> Dated(TrainingSession session)
        => session.Occurrences.Where(day => day.PostponedAt is null).Select(day => day.Schedule);

    // An occurrence moved elsewhere keeps the room it moved to (ADR 0195).
    private static IEnumerable<OccurrenceSchedule> AtTheUsualPlace(TrainingSession session)
        => session.Occurrences.Where(day => day.PostponedAt is null && day.ReplacementVenue is null).Select(day => day.Schedule);

    /// <summary>The managed room one occurrence is held in, if any.</summary>
    internal static RoomCode? RoomOf(TrainingSession session, TrainingOccurrence? occurrence)
        => session.Delivery?.At(occurrence?.ReplacementVenue).Location?.RoomCode;

    // All reads of competing bookings take place after the room lock is acquired. The lock
    // remains held through the same save that makes these dates visible to the next caller.
    internal async Task<Result<TrainingSession>> ConfirmAsync(
        ITrainingSessionRepository sessions, TrainingSession session,
        Func<Task<Result<TrainingSession>>> confirm, CancellationToken cancellationToken)
    {
        if (_room(session) is not { } room)
        {
            return await confirm();
        }

        await using var reservation = await sessions.LockRoomAsync(room, cancellationToken);
        var availableResult = await CheckAsync(sessions, session, room, _dates(session), cancellationToken);
        return await availableResult.MatchAsync(async () =>
        {
            var changeResult = await confirm();
            return await changeResult.MatchAsync(async saved =>
            {
                await reservation.CommitAsync(cancellationToken);
                return Result<TrainingSession>.Success(saved);
            }, Result<TrainingSession>.FailureAsync);
        }, Result<TrainingSession>.FailureAsync);
    }

    internal static async Task<Result> CheckAsync(ITrainingSessionRepository sessions, TrainingSession session,
        RoomCode room, IEnumerable<OccurrenceSchedule> dates, CancellationToken cancellationToken)
    {
        var requested = dates.ToArray();
        if (requested.Length == 0)
        {
            return Result.Success();
        }

        var booked = await sessions.GetRoomBookingsAsync(room, session.Id,
            requested.Min(day => day.StartsAt), requested.Max(day => day.EndsAt), cancellationToken);

        // A closure refuses new bookings. The class that already holds this room at this time may stay
        // while something else about it changes (ADR 0205).
        var held = session.Status == TrainingSessionStatus.Published
            ? session.Occurrences.Where(day => day.PostponedAt is null && room.Equals(RoomOf(session, day)))
                .Select(day => day.Schedule).ToHashSet()
            : [];
        var closed = await sessions.GetRoomClosuresAsync(room,
            requested.Min(day => day.StartsAt), requested.Max(day => day.EndsAt), cancellationToken);

        return RoomCode.CheckAvailability(requested, booked)
            .Bind(() => ClosurePeriod.CheckOpen(requested.Where(day => !held.Contains(day)), closed));
    }
}
