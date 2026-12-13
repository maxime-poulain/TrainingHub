using TrainingHub.Shared.Api.Contracts;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// The body of <c>POST /TrainingSession</c>.
/// </summary>
/// <remarks>
/// Only the training is the caller's to name. No trainer: the session's trainer is the account
/// that owns the training, read from the Training Catalog. No session identifier either — the API
/// does not let a client choose the identity of a resource it is creating. And nothing else,
/// because a session starts as a draft: its occurrences are planned one by one afterward, and
/// everything it must have is asked for when it is published.
/// </remarks>
public sealed class CreateTrainingSessionHttpRequest
{
    /// <summary>The training the session will deliver.</summary>
    [NotEmptyIdentifier]
    public Guid TrainingId { get; init; }
}
