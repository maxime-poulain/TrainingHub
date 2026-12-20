using TrainingHub.Shared.Scheduling.Domain;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>A member joining a session's waiting list or leaving their particular entry.</summary>
public sealed record WaitingListRequest(
    Guid TrainingSessionId,
    Guid? WaitingEntryId,
    UserId Participant,
    TrainerId? ParticipantAsTrainer);
