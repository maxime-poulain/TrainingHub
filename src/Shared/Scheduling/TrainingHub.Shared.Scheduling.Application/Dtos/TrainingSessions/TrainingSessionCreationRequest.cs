namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// What the layered application service accepts to start a training session.
/// </summary>
/// <remarks>
/// One field, because a draft promises nothing: everything else a session must have is asked for
/// when it is published. No trainer either: the session's trainer is the account that owns the
/// training, which the service reads from the Training Catalog rather than from its caller.
/// </remarks>
public sealed class TrainingSessionCreationRequest
{
    /// <summary>
    /// The training the session will deliver.
    /// </summary>
    public Guid TrainingId { get; init; }
}
