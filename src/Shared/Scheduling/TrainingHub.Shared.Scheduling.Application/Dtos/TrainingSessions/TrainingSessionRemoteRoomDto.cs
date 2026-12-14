namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// Where a training session is joined remotely, as its trainer reads it back.
/// </summary>
public sealed class TrainingSessionRemoteRoomDto
{
    /// <summary>
    /// The address of the remote room.
    /// </summary>
    public string Url { get; init; } = null!;

    /// <summary>
    /// What to know before opening the remote room, when anything needs saying.
    /// </summary>
    public string? Instructions { get; init; }
}
