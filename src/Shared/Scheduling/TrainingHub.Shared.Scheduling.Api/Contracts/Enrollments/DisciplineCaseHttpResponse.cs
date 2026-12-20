namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>Facts needed for a decision on one enrollment, without account identifiers or private notes.</summary>
public sealed class DisciplineCaseHttpResponse
{
    /// <summary>The selected session.</summary>
    public required Guid TrainingSessionId { get; init; }

    /// <summary>The selected enrollment.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>Training title when reviewing multiple sessions.</summary>
    public string? TrainingTitle { get; init; }

    /// <summary>First start, including any interrupted start.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>Final end, exclusive.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>Whether the session is in progress at read time.</summary>
    public required bool InProgress { get; init; }

    /// <summary>When participation ended, if an exclusion is in force.</summary>
    public DateTimeOffset? ExcludedAt { get; init; }

    /// <summary>Whether the domain allows ordinary grounds at the time of this read.</summary>
    public required bool ThresholdMet { get; init; }

    /// <summary>Minor reprimands on this enrollment.</summary>
    public required IReadOnlyList<DateTimeOffset> MinorReprimands { get; init; }

    /// <summary>Serious reprimands short of immediate exclusion.</summary>
    public required IReadOnlyList<DateTimeOffset> SeriousReprimands { get; init; }

    /// <summary>Reason for the active exclusion.</summary>
    public string? Motive { get; init; }

    /// <summary>Justification to explain at the meeting.</summary>
    public string? Explanation { get; init; }

    /// <summary>When the document was handed over.</summary>
    public DateTimeOffset? DeliveredAt { get; init; }

    /// <summary>How the meeting took place.</summary>
    public string? MeetingMode { get; init; }

    /// <summary>Last day to sign in Brussels.</summary>
    public DateOnly? SignatureDeadline { get; init; }

    /// <summary>Kind of signature received.</summary>
    public string? SignatureMethod { get; init; }

    /// <summary>When the participant signed.</summary>
    public DateTimeOffset? SignedAt { get; init; }

    /// <summary>When the participant declined to sign.</summary>
    public DateTimeOffset? RefusedAt { get; init; }

    /// <summary>Whether the document permits payment.</summary>
    public bool CanPay { get; init; }

    /// <summary>Amount including VAT due on exclusion, pending when absent.</summary>
    public decimal? RefundDue { get; init; }

    /// <summary>History including corrections, in recording order.</summary>
    public IReadOnlyList<ReprimandHttpResponse> Reprimands { get; init; } = [];
}
