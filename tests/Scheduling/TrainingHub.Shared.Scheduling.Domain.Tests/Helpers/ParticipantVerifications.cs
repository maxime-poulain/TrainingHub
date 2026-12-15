using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// Answers whether a participant proved their address with one fixed answer, for every account.
/// </summary>
/// <param name="verified">The answer.</param>
public sealed class ParticipantVerifications(bool verified = true) : IParticipantVerification
{
    /// <inheritdoc />
    public Task<bool> IsVerifiedAsync(UserId participant, CancellationToken cancellationToken = default)
        => Task.FromResult(verified);
}
