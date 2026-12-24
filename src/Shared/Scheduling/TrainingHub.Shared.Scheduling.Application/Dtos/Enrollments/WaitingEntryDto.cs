using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>The caller's own request. Access instructions stay private until enrollment.</summary>
public sealed class WaitingEntryDto
{
    /// <summary>The particular waiting request.</summary>
    public required Guid Id { get; init; }

    /// <summary>The training being offered.</summary>
    public required Guid TrainingId { get; init; }

    /// <summary>The exclusive deadline, absent while waiting.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>
    /// The instant enrollment opens to everybody, only while the seat is held before it (WAI-12).
    /// </summary>
    public DateTimeOffset? OpensToEverybodyAt { get; init; }

    /// <summary>
    /// The exclusive end of the priority for the next session of the training, only for a request that
    /// outlived its own session (WAI-14).
    /// </summary>
    public DateTimeOffset? PriorityUntil { get; init; }

    /// <summary>Whether this is a private exception after enrollment closed.</summary>
    public bool LateInvitation { get; init; }

    /// <summary>Whether the invitation is for remote participation.</summary>
    public bool Remote { get; init; }

    /// <summary>The venue a room session publishes, if it names one.</summary>
    public string? VenueName { get; init; }

    /// <summary>The city of the room, if the session has one.</summary>
    public string? City { get; init; }

    /// <summary>
    /// A late invitation and a seat held before the opening require confirmation of the displayed terms.
    /// </summary>
    public string? OfferRevision => LateInvitation || OpensToEverybodyAt is not null
        ? LateOfferRevision.For(WaitingEntryId.Create(Id), Remote, AmountIncludingVat,
            Occurrences.Select(day => (day.StartsAt, day.EndsAt, day.Postponed, day.MovedToVenue, day.MovedToCity)), VenueName, City).Reference
        : null;

    /// <summary>The current total in euros.</summary>
    public required decimal AmountIncludingVat { get; init; }

    /// <summary>All dates covered by this request.</summary>
    public required IReadOnlyList<SessionOccurrenceDto> Occurrences { get; init; }
}
