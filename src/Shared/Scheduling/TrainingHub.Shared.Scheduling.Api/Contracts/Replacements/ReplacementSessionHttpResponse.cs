using TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Replacements;

/// <summary>Occurrence-level replacement details.</summary>
public sealed class ReplacementSessionHttpResponse
{
    /// <summary>TrainingSessionId.</summary>
    public required Guid TrainingSessionId { get; init; }

    /// <summary>Title.</summary>
    public required string? Title { get; init; }

    /// <summary>The current trainer has access to the roster at the instant of this read.</summary>
    public required bool CanReviewParticipants { get; init; }

    /// <summary>Slots.</summary>
    public required List<ReplacementSlotHttpResponse> Slots { get; init; }

    /// <summary>
    /// The classes called off, the earliest first. Always empty for a colleague who only teaches
    /// some of the session's classes.
    /// </summary>
    public required List<CanceledOccurrenceHttpResponse> CanceledOccurrences { get; init; }
}
