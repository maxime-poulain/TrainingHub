using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// The body of <c>PUT /TrainingSession/{trainingSessionId}/delivery</c>.
/// </summary>
/// <remarks>
/// The mode, a <c>place</c> and a <c>remoteRoom</c>, each sent whole or not at all, and a capacity
/// for each side. Which of them a mode needs, and which it has no use for, is the domain's rule,
/// and it answers a missing or superfluous part with its own code rather than this contract
/// guessing. What this contract refuses is a shape: a mode that is missing, or a place or a remote
/// room sent without the fields it is made of.
/// </remarks>
public sealed class ChangeTrainingSessionDeliveryHttpRequest
{
    /// <summary>How the session is delivered: <c>Onsite</c>, <c>Remote</c> or <c>Hybrid</c>.</summary>
    [Required]
    public string Mode { get; init; } = null!;

    /// <summary>The place, for a session delivered on site.</summary>
    public TrainingSessionPlaceHttpRequest? Place { get; init; }

    /// <summary>The seats of the room.</summary>
    public int? OnsiteCapacity { get; init; }

    /// <summary>The remote room, for a session delivered remotely.</summary>
    public TrainingSessionRemoteRoomHttpRequest? RemoteRoom { get; init; }

    /// <summary>The seats of the remote room.</summary>
    public int? RemoteCapacity { get; init; }
}
