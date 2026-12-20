namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>One incident and any correction, scoped to this enrollment.</summary>
public sealed class ReprimandDto
{
    /// <summary>Stable position in the enrollment history.</summary>
    public required int Index { get; init; }

    /// <summary>Level of the incident.</summary>
    public required string Severity { get; init; }

    /// <summary>Facts supporting the decision.</summary>
    public required string Justification { get; init; }

    /// <summary>When the incident was recorded.</summary>
    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>When administration corrected the incident.</summary>
    public DateTimeOffset? CorrectedAt { get; init; }

    /// <summary>Why the record was corrected.</summary>
    public string? CorrectionReason { get; init; }
}
