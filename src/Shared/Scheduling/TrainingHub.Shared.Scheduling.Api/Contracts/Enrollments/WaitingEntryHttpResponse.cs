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

    /// <summary>The current total in euros.</summary>
    public required decimal AmountIncludingVat { get; init; }

    /// <summary>All dates covered by this request.</summary>
    public required IReadOnlyList<SessionOccurrenceHttpResponse> Occurrences { get; init; }
}
