namespace TrainingHub.Shared.Api.Contracts.Auth;

/// <summary>
/// The body of a <c>201</c> from <c>POST /Auth/become-trainer</c>.
/// </summary>
/// <remarks>
/// The identifier of the trainer created, as every creation repeats it beside its <c>Location</c>,
/// and a token that names it: the one the caller holds does not, and the trainer surface reads
/// nothing else (ADR 0126).
/// </remarks>
public sealed class BecomeTrainerHttpResponse
{
    /// <summary>The new trainer's identifier.</summary>
    public required Guid TrainerId { get; init; }

    /// <summary>A fresh token for the same account, carrying the trainer's claims.</summary>
    public required string Token { get; init; }
}
