namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// How a training session is delivered, as its trainer reads it back.
/// </summary>
/// <remarks>
/// Shaped like <see cref="ChangeTrainingSessionDeliveryHttpRequest"/>, so what a trainer sent is
/// what they read: a place or a remote room the mode has no use for is absent.
/// </remarks>
public sealed class TrainingSessionDeliveryHttpResponse
{
    /// <summary>How the session is delivered: <c>Onsite</c>, <c>Remote</c> or <c>Hybrid</c>.</summary>
    public required string Mode { get; init; }

    /// <summary>The place, for a session delivered on site.</summary>
    public TrainingSessionPlaceHttpResponse? Place { get; init; }

    /// <summary>The seats of the room, for a session delivered on site.</summary>
    public int? OnsiteCapacity { get; init; }

    /// <summary>The remote room, for a session delivered remotely.</summary>
    public TrainingSessionRemoteRoomHttpResponse? RemoteRoom { get; init; }

    /// <summary>The seats of the remote room, for a session delivered remotely.</summary>
    public int? RemoteCapacity { get; init; }
}
