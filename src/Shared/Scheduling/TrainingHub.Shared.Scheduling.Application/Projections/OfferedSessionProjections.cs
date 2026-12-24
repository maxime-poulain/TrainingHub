using System.Linq.Expressions;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>
/// An offered session as anybody reads it, written once for both stacks (ADR 0128).
/// </summary>
/// <remarks>
/// Only a session the offer selected is projected: published, so it has a delivery, an enrollment
/// period and a price. The projection says so rather than inventing a default for each.
/// </remarks>
public static class OfferedSessionProjections
{
    /// <summary>
    /// The projection, for a query to translate: the delivery is one stored document, so it is read
    /// whole from its column and its parts here, as the session's own projection does.
    /// </summary>
    public static Expression<Func<TrainingSession, OfferedSessionDto>> ToOfferedDtoExpression(DateTimeOffset now) =>
        session => new OfferedSessionDto
        {
            Id = session.Id.Value,
            Occurrences = session.Occurrences
                .OrderBy(occurrence => occurrence.Schedule.StartsAt)
                .Select(occurrence => OccurrenceOf(occurrence))
                .ToList(),
            Mode = ModeOf(session.Delivery),
            VenueName = VenueNameOf(session.Delivery),
            City = CityOf(session.Delivery),
            Price = PriceOf(session.Price),
            EnrollmentOpensAt = session.EnrollmentPeriod == null ? default : session.EnrollmentPeriod.OpensAt,
            EnrollmentClosesAt = session.EnrollmentPeriod == null ? default : session.EnrollmentPeriod.ClosesAt,
            OnsiteSeatsLeft = OnsiteSeatsLeft(
                session.Delivery,
                session.Occurrences.Select(occurrence => RoomOf(occurrence)).ToList(),
                // Before the opening, every held seat ends at the opening at the latest: subtracting it would
                // reveal a private offer, and be wrong for whoever reads the number (ADR 0213).
                session.EnrollmentPeriod == null || session.EnrollmentPeriod.OpensAt > now
                    ? 0
                    : session.WaitingEntries.Count(entry => entry.ExpiresAt == null || entry.ExpiresAt > now))
        };

    private static TrainingSessionPriceDto PriceOf(Price? price) => price.ToPriceDto() ?? throw Unpublished();

    private static string ModeOf(DeliveryConfiguration? delivery) => (delivery ?? throw Unpublished()).Mode.Name;

    private static string? VenueNameOf(DeliveryConfiguration? delivery) => delivery?.Location?.VenueName?.Value;

    private static string? CityOf(DeliveryConfiguration? delivery) => delivery?.Location?.Address.City;

    // The room's capacity less what is taken in it on its fullest occurrence, since a member enrolls for
    // every occurrence (ADR 0142), or none when the session has no room. Never below zero: the capacity
    // is never lowered under the seats taken. A remote room has no capacity, so nothing is left to
    // count for it (ADR 0141).
    private static int? OnsiteSeatsLeft(DeliveryConfiguration? delivery, List<RoomUse> rooms, int protectedPlaces)
        => delivery?.OnsiteCapacity is { } capacity
            ? Math.Max(0, rooms.Select(room => (room.Seats ?? capacity.Seats) - room.Taken).DefaultIfEmpty(capacity.Seats).Min() - protectedPlaces)
            : null;

    // The seats taken for one occurrence, and those of its room when it is held elsewhere (ADR 0195).
    private static RoomUse RoomOf(TrainingOccurrence occurrence)
        => new(occurrence.Occupancy.Onsite, occurrence.ReplacementVenue?.Capacity.Seats);

    // A method rather than an initializer inside the expression: the place an occurrence moved to is
    // read from one stored document, as in TrainingSessionProjections.
    private static SessionOccurrenceDto OccurrenceOf(TrainingOccurrence occurrence) => new()
    {
        StartsAt = occurrence.Schedule.StartsAt,
        EndsAt = occurrence.Schedule.EndsAt,
        Postponed = occurrence.AwaitsNewDate,
        MovedToCity = occurrence.ReplacementVenue?.Location.Address.City,
        MovedToVenue = occurrence.ReplacementVenue?.Location.VenueName?.Value
    };

    private sealed record RoomUse(int Taken, int? Seats);

    private static InvalidOperationException Unpublished()
        => new("Only a published session is offered, and a published session has a delivery and a price.");
}
