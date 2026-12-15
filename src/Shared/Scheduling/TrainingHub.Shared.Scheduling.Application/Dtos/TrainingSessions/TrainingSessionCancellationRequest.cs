namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// What the layered stack's application service accepts to cancel a training session.
/// </summary>
public sealed class TrainingSessionCancellationRequest
{
    /// <summary>
    /// The name of the cause the trainer chose: <c>TrainerUnavailable</c>, <c>VenueUnavailable</c>,
    /// <c>InsufficientDemand</c> or <c>Other</c>.
    /// </summary>
    public string Cause { get; init; } = null!;

    /// <summary>
    /// What the trainer wants to add, if anything. Confidential.
    /// </summary>
    public string? Note { get; init; }
}
