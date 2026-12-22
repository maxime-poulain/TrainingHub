using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

namespace TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;

/// <summary>Teaching duties visible to this caller.</summary>
public sealed record ReplacementSessionDto(
    Guid TrainingSessionId,
    string? Title,
    List<ReplacementSlotDto> Slots,
    IReadOnlyList<CanceledOccurrenceDto> CanceledOccurrences,
    bool CanReviewParticipants);
