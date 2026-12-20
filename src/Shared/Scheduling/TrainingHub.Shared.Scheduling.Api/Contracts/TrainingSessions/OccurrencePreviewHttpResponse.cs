namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>Proposed local dates without reservations.</summary>
public sealed class OccurrencePreviewHttpResponse
{
    /// <summary>The full selection, including occupied slots.</summary>
    public required IReadOnlyList<OccurrencePreviewItemHttpResponse> Occurrences { get; init; }
}

/// <summary>One proposed local date.</summary>
public sealed class OccurrencePreviewItemHttpResponse
{
    /// <summary>The local date of the start.</summary>
    public required DateOnly Day { get; init; }

    /// <summary>Whether the trainer is already committed during these hours.</summary>
    public required bool Occupied { get; init; }
}
