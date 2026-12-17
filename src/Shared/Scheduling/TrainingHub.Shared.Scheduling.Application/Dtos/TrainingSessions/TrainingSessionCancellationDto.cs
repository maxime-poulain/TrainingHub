namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// Why and when a training session was canceled, as its trainer reads it.
/// </summary>
/// <remarks>
/// The note is the trainer's own and confidential: only that trainer reads a session, and the
/// notice its participants receive reads the cause alone (ADR 0132).
/// </remarks>
public sealed class TrainingSessionCancellationDto
{
    /// <summary>
    /// The name of the cause, one of the closed set the domain declares.
    /// </summary>
    public string Cause { get; init; } = null!;

    /// <summary>
    /// The instant the session was canceled.
    /// </summary>
    public DateTimeOffset CanceledAt { get; init; }

    /// <summary>
    /// Whether the system canceled the session by itself, rather than its trainer.
    /// </summary>
    public bool ByTheSystem { get; init; }

    /// <summary>
    /// What the trainer wrote about it, or <see langword="null"/> when nothing was.
    /// </summary>
    public string? Note { get; init; }
}
