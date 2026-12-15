using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// Cancels a published training session, for a cause the trainer chooses.
/// </summary>
public sealed class CancelTrainingSessionHttpRequest
{
    /// <summary>
    /// Why the session is canceled: <c>TrainerUnavailable</c>, <c>VenueUnavailable</c>,
    /// <c>InsufficientDemand</c> or <c>Other</c>. Participants will be told this, never the note.
    /// </summary>
    [Required]
    public string Cause { get; init; } = null!;

    /// <summary>
    /// What the trainer wants to add, at most 500 characters. Confidential.
    /// </summary>
    public string? Note { get; init; }
}
