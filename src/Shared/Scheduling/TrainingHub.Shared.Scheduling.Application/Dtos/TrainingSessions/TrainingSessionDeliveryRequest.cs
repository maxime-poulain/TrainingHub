using TrainingHub.Shared.Scheduling.Application.Factories;

namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// What the layered application service accepts to say how a training session is delivered.
/// </summary>
/// <remarks>
/// The mode, and the place and the remote room each sent whole or not at all. Which of them a mode
/// needs, and which it has no use for, is the domain's rule, so a part that is missing or out of
/// place is refused by <c>DeliveryConfiguration</c> rather than guessed here.
/// </remarks>
public sealed class TrainingSessionDeliveryRequest
{
    /// <summary>
    /// The name of the delivery mode: <c>Onsite</c>, <c>Remote</c> or <c>Hybrid</c>.
    /// </summary>
    public string Mode { get; init; } = null!;

    /// <summary>
    /// The place, for a session delivered on site.
    /// </summary>
    public TrainingLocationParts? Place { get; init; }

    /// <summary>
    /// The seats of the room.
    /// </summary>
    public int? OnsiteCapacity { get; init; }

    /// <summary>
    /// The remote room, for a session delivered remotely.
    /// </summary>
    public RemoteAccessParts? RemoteRoom { get; init; }

    /// <summary>
    /// The seats of the remote room.
    /// </summary>
    public int? RemoteCapacity { get; init; }
}
