namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// How a training session is delivered, as its trainer reads it back.
/// </summary>
/// <remarks>
/// Shaped like the request that set it, so what a trainer sent is what they read: a place or a
/// remote room the mode has no use for is <see langword="null"/>.
/// </remarks>
public sealed class TrainingSessionDeliveryDto
{
    /// <summary>
    /// The name of the delivery mode, one of the closed set the domain declares.
    /// </summary>
    public string Mode { get; init; } = null!;

    /// <summary>
    /// The place, for a session delivered on site.
    /// </summary>
    public TrainingSessionPlaceDto? Place { get; init; }

    /// <summary>
    /// The seats of the room, for a session delivered on site.
    /// </summary>
    public int? OnsiteCapacity { get; init; }

    /// <summary>
    /// The remote room, for a session delivered remotely.
    /// </summary>
    public TrainingSessionRemoteRoomDto? RemoteRoom { get; init; }

    /// <summary>
    /// The seats of the remote room, for a session delivered remotely.
    /// </summary>
    public int? RemoteCapacity { get; init; }
}
