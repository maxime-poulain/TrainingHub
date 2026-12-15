namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// Why and when a training session was canceled, within <see cref="TrainingSessionHttpResponse"/>.
/// </summary>
public sealed class TrainingSessionCancellationHttpResponse
{
    /// <summary>
    /// Why: <c>TrainerUnavailable</c>, <c>VenueUnavailable</c>, <c>InsufficientDemand</c> or
    /// <c>Other</c> when the trainer canceled it; <c>TrainingWithdrawn</c>, <c>TrainerWithdrawn</c>
    /// or <c>BelowMinimum</c> when the system did.
    /// </summary>
    public required string Cause { get; init; }

    /// <summary>
    /// The instant the session was canceled.
    /// </summary>
    public required DateTimeOffset CanceledAt { get; init; }

    /// <summary>
    /// Whether the system canceled the session by itself, rather than its trainer.
    /// </summary>
    public required bool ByTheSystem { get; init; }

    /// <summary>
    /// What the trainer wrote about it, or absent when nothing was. Confidential.
    /// </summary>
    public string? Note { get; init; }
}
