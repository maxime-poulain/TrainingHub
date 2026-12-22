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

    /// <summary>Whether this is a private exception after enrollment closed.</summary>
    public bool LateInvitation { get; init; }

    /// <summary>Whether the invitation is for remote participation.</summary>
    public bool Remote { get; init; }

    /// <summary>Only a late invitation requires confirmation of the displayed terms.</summary>
    public string? OfferRevision => LateInvitation
        ? LateOfferRevision.For(WaitingEntryId.Create(Id), Remote, AmountIncludingVat,
            Occurrences.Select(day => (day.StartsAt, day.EndsAt, day.Postponed))).Reference
        : null;

    /// <summary>The current total in euros.</summary>
    public required decimal AmountIncludingVat { get; init; }

    /// <summary>All dates covered by this request.</summary>
    public required IReadOnlyList<SessionOccurrenceDto> Occurrences { get; init; }
}
