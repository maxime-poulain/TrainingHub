namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>Evidence of observed attendance for one enrollment, issued to its participant.</summary>
public sealed class AttendanceStatementHttpResponse
{
    /// <summary>The account holder's current name.</summary>
    public required string ParticipantName { get; init; }

    /// <summary>The title at enrollment, or the current title for an older enrollment.</summary>
    public required string TrainingTitle { get; init; }

    /// <summary>When the participant requested this copy.</summary>
    public required DateTimeOffset IssuedAt { get; init; }

    /// <summary>Compare this reference with a fresh copy to check for changes.</summary>
    public required string Revision { get; init; }

    /// <summary>Confirmed teaching with observed participation, in chronological order.</summary>
    public required IReadOnlyList<AttestedOccurrenceHttpResponse> Occurrences { get; init; }
}
