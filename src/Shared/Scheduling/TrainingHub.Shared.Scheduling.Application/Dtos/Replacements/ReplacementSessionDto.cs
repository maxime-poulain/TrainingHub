namespace TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;

/// <summary>Teaching duties visible to this caller.</summary>
public sealed record ReplacementSessionDto(
    Guid TrainingSessionId,
    string? Title,
    List<ReplacementSlotDto> Slots,
    bool CanReviewParticipants);
