namespace TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;

/// <summary>Teaching duties visible to this caller.</summary>
public sealed record ReplacementSlotDto(
    Guid OccurrenceId,
    Guid AssignedTrainerId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    bool NeedsReplacement,
    bool Postponed,
    DateTimeOffset? PostponedAt,
    bool CanPropose,
    bool CanPostpone,
    bool CanViewAbsences,
    bool CanTakeAttendance,
    Guid? InvitationId,
    Guid? CandidateId,
    DateTimeOffset? ProposedStart,
    DateTimeOffset? ProposedEnd,
    DateTimeOffset? ExpiresAt);
