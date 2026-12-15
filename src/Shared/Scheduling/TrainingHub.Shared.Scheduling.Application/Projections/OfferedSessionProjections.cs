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
    public static readonly Expression<Func<TrainingSession, OfferedSessionDto>> ToOfferedDtoExpression =
        session => new OfferedSessionDto
        {
            Id = session.Id.Value,
            Occurrences = session.Occurrences
                .OrderBy(occurrence => occurrence.Schedule.StartsAt)
                .Select(occurrence => new SessionOccurrenceDto
                {
                    StartsAt = occurrence.Schedule.StartsAt,
                    EndsAt = occurrence.Schedule.EndsAt
                })
                .ToList(),
            Mode = ModeOf(session.Delivery),
            VenueName = VenueNameOf(session.Delivery),
            City = CityOf(session.Delivery),
            Price = PriceOf(session.Price),
            EnrollmentOpensAt = session.EnrollmentPeriod == null ? default : session.EnrollmentPeriod.OpensAt,
            EnrollmentClosesAt = session.EnrollmentPeriod == null ? default : session.EnrollmentPeriod.ClosesAt,
            OnsiteSeatsLeft = OnsiteSeatsLeft(session.Delivery, session.Occupancy),
            RemoteSeatsLeft = RemoteSeatsLeft(session.Delivery, session.Occupancy)
        };

    // Compiled once for the lifetime of the process, for the stack that maps aggregates.
    private static readonly Func<TrainingSession, OfferedSessionDto> Compiled = ToOfferedDtoExpression.Compile();

    /// <summary>
    /// Projects an offered session the layered stack has loaded.
    /// </summary>
    /// <param name="session">A session the offer selected.</param>
    /// <returns>The read model.</returns>
    public static OfferedSessionDto ToOfferedDto(this TrainingSession session) => Compiled(session);

    private static TrainingSessionPriceDto PriceOf(Price? price) => price.ToPriceDto() ?? throw Unpublished();

    private static string ModeOf(DeliveryConfiguration? delivery) => (delivery ?? throw Unpublished()).Mode.Name;

    private static string? VenueNameOf(DeliveryConfiguration? delivery) => delivery?.Location?.VenueName?.Value;

    private static string? CityOf(DeliveryConfiguration? delivery) => delivery?.Location?.Address.City;

    // One method per compartment rather than one taking the choice: a value object handed to a
    // client method inside a query is a constant EF Core refuses to capture.
    private static int? OnsiteSeatsLeft(DeliveryConfiguration? delivery, SeatOccupancy occupancy)
        => SeatsLeft(delivery?.OnsiteCapacity, occupancy.Onsite);

    private static int? RemoteSeatsLeft(DeliveryConfiguration? delivery, SeatOccupancy occupancy)
        => SeatsLeft(delivery?.RemoteCapacity, occupancy.Remote);

    // The capacity less what is taken, or none when the delivery offers no such seat. Never below
    // zero: a capacity is never lowered under the seats taken.
    private static int? SeatsLeft(Capacity? capacity, int taken)
        => capacity is null ? null : Math.Max(0, capacity.Seats - taken);

    private static InvalidOperationException Unpublished()
        => new("Only a published session is offered, and a published session has a delivery and a price.");
}
