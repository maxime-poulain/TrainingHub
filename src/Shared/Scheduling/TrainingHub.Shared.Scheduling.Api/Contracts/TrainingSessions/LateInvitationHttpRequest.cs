using TrainingHub.Shared.Api.Contracts;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>The trainer's authorization for one private invitation.</summary>
public sealed class LateInvitationHttpRequest
{
    /// <summary>The account reference shared by the member. Omit to invite next in line onsite.</summary>
    [NotEmptyIdentifier]
    public Guid? MemberId { get; init; }

    /// <summary>Whether to invite the named member to attend remotely.</summary>
    public bool Remote { get; init; }
}
