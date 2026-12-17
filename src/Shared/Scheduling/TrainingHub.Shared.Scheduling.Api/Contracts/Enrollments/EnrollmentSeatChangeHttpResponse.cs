namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>
/// One change of seat the participant made for one occurrence (ADR 0142).
/// </summary>
public sealed class EnrollmentSeatChangeHttpResponse
{
    /// <summary>The occurrence whose seat changed.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>The seat held for it until then: <c>Onsite</c> or <c>Remote</c>.</summary>
    public required string PreviousSeat { get; init; }

    /// <summary>The seat held for it since: <c>Onsite</c> or <c>Remote</c>.</summary>
    public required string NewSeat { get; init; }

    /// <summary>When the change was made.</summary>
    public required DateTimeOffset ChangedAt { get; init; }
}
