using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// The remote room a training session is joined in, within
/// <see cref="ChangeTrainingSessionDeliveryHttpRequest"/>.
/// </summary>
public sealed class TrainingSessionRemoteRoomHttpRequest
{
    /// <summary>The address of the remote room, an absolute HTTPS address.</summary>
    [Required]
    public string Url { get; init; } = null!;

    /// <summary>What a participant needs to know before opening the remote room.</summary>
    public string? Instructions { get; init; }
}
