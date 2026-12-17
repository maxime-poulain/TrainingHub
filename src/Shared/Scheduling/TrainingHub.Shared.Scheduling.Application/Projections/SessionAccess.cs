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
/// The holder of a confirmed enrollment reads how to get in from the seat they hold, and nothing
/// else: the place for a seat in the room, the remote room for a seat in the remote room. A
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
            : new SessionAccessDto
            {
                VenueName = delivery.Location?.VenueName?.Value,
                Street = delivery.Location?.Address.Street,
                PostalCode = delivery.Location?.Address.PostalCode,
                City = delivery.Location?.Address.City,
                OnsiteInstructions = delivery.Location?.Instructions?.Value,
                RemoteUrl = delivery.RemoteAccess?.Url.AbsoluteUri,
                RemoteInstructions = delivery.RemoteAccess?.Instructions?.Value
            };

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
    /// <param name="seat">The kind of seat it holds, as the domain names it.</param>
    /// <param name="everything">What the session gives every kind of seat.</param>
    /// <returns>The place or the remote room, or <see langword="null"/> when the enrollment reads nothing.</returns>
    public static SessionAccessDto? For(string status, string seat, SessionAccessDto? everything)
    {
        if (everything is null || status != EnrollmentStatus.Confirmed.Name)
        {
            return null;
        }

        return seat == DeliveryChoice.Remote.Name
            ? new SessionAccessDto
            {
                RemoteUrl = everything.RemoteUrl,
                RemoteInstructions = everything.RemoteInstructions
            }
            : new SessionAccessDto
            {
                VenueName = everything.VenueName,
                Street = everything.Street,
                PostalCode = everything.PostalCode,
                City = everything.City,
                OnsiteInstructions = everything.OnsiteInstructions
            };
    }
}
