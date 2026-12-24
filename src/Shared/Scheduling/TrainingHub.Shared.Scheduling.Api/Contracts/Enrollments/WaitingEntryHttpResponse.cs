using TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>The caller's own request. Access instructions stay private until enrollment.</summary>
public sealed class WaitingEntryHttpResponse
{
    /// <summary>The particular waiting request.</summary>
    public required Guid Id { get; init; }

    /// <summary>The training being offered.</summary>
    public required Guid TrainingId { get; init; }

    /// <summary>The exclusive deadline, absent while waiting.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>
    /// The instant enrollment opens to everybody, present only while the seat is held before it, thanks to
    /// the priority of an earlier request.
    /// </summary>
    public DateTimeOffset? OpensToEverybodyAt { get; init; }

    /// <summary>
    /// The exclusive end of the caller's priority for the next session of the training, present only once
    /// the request outlived its own session.
    /// </summary>
    public DateTimeOffset? PriorityUntil { get; init; }

    /// <summary>Whether this is a private exception after enrollment closed.</summary>
    public bool LateInvitation { get; init; }

    /// <summary>Send this revision back when accepting a late invitation or a seat held before the opening.</summary>
    public string? OfferRevision { get; init; }

    /// <summary>Whether the invitation is for remote participation.</summary>
    public bool Remote { get; init; }

    /// <summary>The venue of the room, if the session names one.</summary>
    public string? VenueName { get; init; }

    /// <summary>The city of the room, if the session has one.</summary>
    public string? City { get; init; }

    /// <summary>The current total in euros.</summary>
    public required decimal AmountIncludingVat { get; init; }

    /// <summary>All dates covered by this request.</summary>
    public required IReadOnlyList<SessionOccurrenceHttpResponse> Occurrences { get; init; }
}
