namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// Where a training session is joined remotely, as its trainer reads it back.
/// </summary>
public sealed class TrainingSessionRemoteRoomHttpResponse
{
    /// <summary>The address of the remote room.</summary>
    public required string Url { get; init; }

    /// <summary>What to know before opening the remote room, when anything needs saying.</summary>
    public string? Instructions { get; init; }
}
