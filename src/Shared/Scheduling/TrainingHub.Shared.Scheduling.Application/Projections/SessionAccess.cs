using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>
/// Which of a session's access details an enrollment may read — decided once, for both stacks
/// and for the confirmation the member is mailed (ADR 0138).
/// </summary>
/// <remarks>
/// The holder of a confirmed enrollment reads how to get in from the seats they hold, and nothing
/// else: the place for a seat in the room, the remote room for a seat in the remote room, and both
/// for a participant who holds one on some occurrences and the other on others (ADR 0142). A
/// withdrawn enrollment, or one canceled with its session, reads nothing, because its holder no
/// longer takes part. The trainer reads the whole delivery through their own session, never here.
/// </remarks>
public static class SessionAccess
{
    /// <summary>
    /// What a session gives every kind of seat, before anybody's seat is taken into account.
    /// </summary>
    /// <param name="delivery">The session's delivery, or <see langword="null"/> while it has none.</param>
    /// <returns>Every access detail the delivery holds, or <see langword="null"/> when there is none.</returns>
    public static SessionAccessDto? Of(DeliveryConfiguration? delivery) =>
        delivery is null
            ? null
            : (delivery.Location is { } location ? OnsiteAt(location) : new SessionAccessDto()) with
            {
                RemoteUrl = delivery.RemoteAccess?.Url.AbsoluteUri,
                RemoteInstructions = delivery.RemoteAccess?.Instructions?.Value
            };

    /// <summary>
    /// How to get into one place, whether it is the session's own or the one an occurrence was moved
    /// to (ADR 0195).
    /// </summary>
    /// <param name="location">The place.</param>
    /// <returns>Its address and what to know to get in.</returns>
    public static SessionAccessDto OnsiteAt(TrainingLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);

        return new SessionAccessDto
        {
            VenueName = location.VenueName?.Value,
            Street = location.Address.Street,
            PostalCode = location.Address.PostalCode,
            City = location.Address.City,
            OnsiteInstructions = location.Instructions?.Value
        };
    }

    /// <summary>
    /// The access as a notice writes it, already narrowed to the enrollment's seat.
    /// </summary>
    /// <param name="access">The access the enrollment may read.</param>
    /// <returns>The same details, in the notices' shape.</returns>
    public static AccessNotice ToNotice(this SessionAccessDto access)
    {
        ArgumentNullException.ThrowIfNull(access);

        return new AccessNotice(
            access.VenueName,
            access.Street,
            access.PostalCode,
            access.City,
            access.OnsiteInstructions,
            access.RemoteUrl,
            access.RemoteInstructions);
    }

    /// <summary>
    /// The part of a session's access an enrollment may read.
    /// </summary>
    /// <param name="status">The enrollment's status, as the domain names it.</param>
    /// <param name="seats">The kinds of seat it holds over the occurrences asked about, as the domain names them.</param>
    /// <param name="everything">What the session gives every kind of seat.</param>
    /// <returns>
    /// The place, the remote room or both, or <see langword="null"/> when the enrollment reads nothing.
    /// </returns>
    public static SessionAccessDto? For(string status, IReadOnlyCollection<string> seats, SessionAccessDto? everything)
    {
        ArgumentNullException.ThrowIfNull(seats);

        if (everything is null || status != EnrollmentStatus.Confirmed.Name)
        {
            return null;
        }

        var inTheRoom = seats.Contains(DeliveryChoice.Onsite.Name);
        var remotely = seats.Contains(DeliveryChoice.Remote.Name);

        return new SessionAccessDto
        {
            VenueName = inTheRoom ? everything.VenueName : null,
            Street = inTheRoom ? everything.Street : null,
            PostalCode = inTheRoom ? everything.PostalCode : null,
            City = inTheRoom ? everything.City : null,
            OnsiteInstructions = inTheRoom ? everything.OnsiteInstructions : null,
            RemoteUrl = remotely ? everything.RemoteUrl : null,
            RemoteInstructions = remotely ? everything.RemoteInstructions : null
        };
    }
}
