using System.Linq.Expressions;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>
/// The one description of how a training session becomes its read model, used by both stacks.
/// </summary>
/// <remarks>
/// Written as an expression so the CQRS query can hand it to the database and read columns, and
/// compiled once for the layered service to apply the very same mapping to the aggregates it
/// loaded. One description, so the two stacks cannot answer two shapes.
/// </remarks>
public static class TrainingSessionProjections
{
    // How a session becomes its read model at an instant. Its occurrences serve twice, so they are handed over
    // once: named in two places of the expression, the database would join them to themselves.
    private static readonly Expression<Func<TrainingSession, DateTimeOffset, TrainingSessionDto>> Projection =
        (session, now) => WithItsOccurrences(new TrainingSessionDto
        {
            Id = session.Id.Value,
            FirstScheduleId = session.FirstScheduleId.Value,
            TrainingId = session.TrainingId.Value,
            Status = session.Status.Name,
            Delivery = DeliveryOf(session.Delivery),
            EnrollmentOpensAt = session.EnrollmentPeriod == null ? null : session.EnrollmentPeriod.OpensAt,
            EnrollmentClosesAt = session.EnrollmentPeriod == null ? null : session.EnrollmentPeriod.ClosesAt,
            MinimumParticipants = CountOf(session.MinimumParticipants),
            Price = session.Price.ToPriceDto(),
            OnsiteSeatsTaken = session.Occupancy.Onsite,
            RemoteSeatsTaken = session.Occupancy.Remote,
            HasEverHadAnEnrollment = session.HasEverHadAnEnrollment,
            EnrollmentSettled = session.EnrollmentSettled,
            KeptForItsParticipants = session.KeptForItsParticipants,
            Cancellation = CancellationOf(session.Cancellation),
            CanceledOccurrences = session.CanceledOccurrences.ToDtos(),
            RowVersion = session.RowVersion,
            // Only a seat held before the opening carries both a deadline and the end of the priority it used.
            PrioritySeatsHeld = session.WaitingEntries.Count(entry => entry.ExpiresAt > now && entry.PriorityEndsAt != null)
        }, session.TrainerId, session.Occurrences.ToList(), session.Replacements.ToList(), now);

    // Compiled once for the lifetime of the process: compilation is expensive enough that doing
    // it per call would be a poor trade for what is otherwise a field-by-field copy.
    private static readonly Func<TrainingSession, DateTimeOffset, TrainingSessionDto> Compiled = Projection.Compile();

    /// <summary>
    /// The mapping at one instant, in the form EF Core can translate.
    /// </summary>
    /// <param name="now">The instant of the read: a seat is held until its deadline, whether or not a worker ended it.</param>
    /// <returns>The projection.</returns>
    public static Expression<Func<TrainingSession, TrainingSessionDto>> ToDtoExpression(DateTimeOffset now)
    {
        // The instant is captured, as in a query written by hand, so EF Core sends it as a parameter. As a
        // constant it would be part of the query, and every read would be translated and cached anew.
        Expression<Func<DateTimeOffset>> instant = () => now;

        return Expression.Lambda<Func<TrainingSession, TrainingSessionDto>>(
            new ParameterReplacement(Projection.Parameters[1], instant.Body).Visit(Projection.Body), Projection.Parameters[0]);
    }

    /// <summary>
    /// Maps a loaded session to its read model.
    /// </summary>
    /// <param name="trainingSession">The session to map.</param>
    /// <param name="now">The instant of the read.</param>
    /// <returns>The read model.</returns>
    public static TrainingSessionDto ToDto(this TrainingSession trainingSession, DateTimeOffset now) => Compiled(trainingSession, now);

    private sealed class ParameterReplacement(ParameterExpression parameter, Expression value) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == parameter ? value : base.VisitParameter(node);
    }

    // The occurrences in the order they take place, and whether a replacement holds the session. The domain
    // decides that here, on what the database handed back, so no query describes the rule a second time.
    private static TrainingSessionDto WithItsOccurrences(TrainingSessionDto session, TrainerId trainerId,
        List<TrainingOccurrence> occurrences, List<TrainerReplacement> replacements, DateTimeOffset now)
        => session with
        {
            Occurrences = [.. occurrences.OrderBy(occurrence => occurrence.Schedule.StartsAt).Select(OccurrenceOf)],
            HeldByAReplacement = ReplacementHold.Holds(trainerId, occurrences, replacements, now)
        };

    // How a delivery configuration reads back, shaped like the request that set it. A method
    // rather than an initializer inside the expression: the configuration is one stored document,
    // so the database hands it back whole and its parts are read here, in the top-level
    // projection, where EF Core evaluates on the client what it cannot translate. The minimum is
    // one converted column, read the same way.
    private static TrainingSessionDeliveryDto? DeliveryOf(DeliveryConfiguration? delivery)
        => delivery is null
            ? null
            : new TrainingSessionDeliveryDto
            {
                Mode = delivery.Mode.Name,
                Place = delivery.Location is null ? null : PlaceOf(delivery.Location),
                OnsiteCapacity = delivery.OnsiteCapacity?.Seats,
                RemoteRoom = delivery.RemoteAccess is null ? null : new TrainingSessionRemoteRoomDto
                {
                    Url = delivery.RemoteAccess.Url.AbsoluteUri,
                    Instructions = delivery.RemoteAccess.Instructions?.Value
                }
            };

    private static TrainingSessionPlaceDto PlaceOf(TrainingLocation location) => new()
    {
        VenueName = location.VenueName?.Value,
        RoomCode = location.RoomCode?.Value,
        Street = location.Address.Street,
        PostalCode = location.Address.PostalCode,
        City = location.Address.City,
        AccessInstructions = location.Instructions?.Value
    };

    /// <summary>
    /// Where an occurrence is held onsite, for its organizers.
    /// </summary>
    /// <param name="delivery">How it is delivered, its own place included.</param>
    /// <returns>The venue, or <see langword="null"/> when it is remote.</returns>
    public static OccurrenceVenueDto? ToVenueDto(this DeliveryConfiguration? delivery)
        => delivery is { Location: { } location, OnsiteCapacity: { } capacity }
            ? new OccurrenceVenueDto(PlaceOf(location), capacity.Seats)
            : null;

    /// <summary>
    /// The places an occurrence was moved to, for its organizers.
    /// </summary>
    /// <param name="changes">The changes, oldest first.</param>
    /// <param name="nameOf">Names an account, when the reader asks for names.</param>
    /// <returns>The read models, in the same order.</returns>
    public static IReadOnlyList<VenueChangeDto> ToDtos(this IEnumerable<VenueChange> changes, Func<Guid, string?>? nameOf = null)
    {
        ArgumentNullException.ThrowIfNull(changes);

        return [.. changes.Select(change => new VenueChangeDto(
            VenueOf(change.PreviousVenue), VenueOf(change.NewVenue), change.Reason.Value, change.ChangedAt,
            nameOf?.Invoke(change.ChangedBy.Value)))];
    }

    private static OccurrenceVenueDto VenueOf(OccurrenceVenue venue) => new(PlaceOf(venue.Location), venue.Capacity.Seats);

    private static int? CountOf(MinimumParticipants? minimumParticipants) => minimumParticipants?.Count;

    /// <summary>
    /// Maps a price — a session's, or the one an enrollment agreed to.
    /// </summary>
    /// <remarks>
    /// Two columns read back whole; the VAT and the amount including it are computed by the domain.
    /// Public so an enrollment's agreed price reads exactly like the session's (ADR 0127).
    /// </remarks>
    /// <param name="price">The price, or <see langword="null"/>.</param>
    /// <returns>The read model, or <see langword="null"/> when there is no price.</returns>
    public static TrainingSessionPriceDto? ToPriceDto(this Price? price)
        => price is null
            ? null
            : new TrainingSessionPriceDto
            {
                AmountExcludingVat = price.AmountExcludingVat,
                VatRate = price.VatRate,
                Vat = price.Vat,
                AmountIncludingVat = price.AmountIncludingVat
            };

    // One stored document, read the way the delivery is: whole from the column, its parts here.
    private static TrainingSessionCancellationDto? CancellationOf(SessionCancellation? cancellation)
        => cancellation is null
            ? null
            : new TrainingSessionCancellationDto
            {
                Cause = cancellation.Cause.Name,
                CanceledAt = cancellation.CanceledAt,
                ByTheSystem = cancellation.CanceledBy is null,
                Note = cancellation.Note?.Value
            };

    /// <summary>
    /// Maps the occurrences a session called off, for its organizers.
    /// </summary>
    /// <param name="occurrences">The stored document, read whole.</param>
    /// <returns>The read models, the earliest first.</returns>
    public static IReadOnlyList<CanceledOccurrenceDto> ToDtos(this IReadOnlyCollection<CanceledOccurrence> occurrences)
    {
        ArgumentNullException.ThrowIfNull(occurrences);

        return
        [
            .. occurrences.OrderBy(occurrence => occurrence.Schedule.StartsAt).Select(occurrence => new CanceledOccurrenceDto
            {
                Id = occurrence.TrainingOccurrenceId.Value,
                StartsAt = occurrence.Schedule.StartsAt,
                EndsAt = occurrence.Schedule.EndsAt,
                Cause = occurrence.Cancellation.Cause.Name,
                CanceledAt = occurrence.Cancellation.CanceledAt,
                Note = occurrence.Cancellation.Note?.Value
            })
        ];
    }

    /// <summary>
    /// Maps an occurrence to the read model, its history of moves included.
    /// </summary>
    /// <param name="trainingOccurrence">The occurrence.</param>
    /// <returns>The read model.</returns>
    public static TrainingOccurrenceDto ToDto(this TrainingOccurrence trainingOccurrence)
    {
        ArgumentNullException.ThrowIfNull(trainingOccurrence);

        return OccurrenceOf(trainingOccurrence);
    }

    // An occurrence with its history of moves. A method rather than an initializer inside the
    // expression: the history is one stored document on the occurrence's row, mapped through a
    // field the expression cannot name, so the database hands back the occurrence whole and its
    // parts are read here, where EF Core evaluates on the client what it cannot translate.
    private static TrainingOccurrenceDto OccurrenceOf(TrainingOccurrence occurrence)
        => new()
        {
            Id = occurrence.Id.Value,
            AssignedToOwner = occurrence.ReplacementTrainerId is null && !occurrence.NeedsReplacement,
            Postponed = occurrence.AwaitsNewDate,
            PostponedAt = occurrence.PostponedAt,
            StartsAt = occurrence.Schedule.StartsAt,
            EndsAt = occurrence.Schedule.EndsAt,
            OnsiteSeatsTaken = occurrence.Occupancy.Onsite,
            RemoteSeatsTaken = occurrence.Occupancy.Remote,
            Reschedules =
            [
                .. occurrence.Reschedules.Select(reschedule => new OccurrenceRescheduleDto
                {
                    PreviousStartsAt = reschedule.PreviousSchedule.StartsAt,
                    PreviousEndsAt = reschedule.PreviousSchedule.EndsAt,
                    StartsAt = reschedule.NewSchedule.StartsAt,
                    EndsAt = reschedule.NewSchedule.EndsAt,
                    Reason = reschedule.Reason.Name,
                    RescheduledAt = reschedule.RescheduledAt,
                    PostponedAt = reschedule.PostponedAt,
                    Note = reschedule.Note?.Value
                })
            ],
            VenueChanges = occurrence.VenueChanges.ToDtos()
        };
}
