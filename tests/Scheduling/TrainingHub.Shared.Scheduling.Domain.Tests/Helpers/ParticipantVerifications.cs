using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// Answers whether a participant proved their address with one fixed answer, for every account but one if needed.
/// </summary>
/// <param name="verified">The answer.</param>
/// <param name="unproved">An account that has not proved its address, whatever the answer for the others.</param>
public sealed class ParticipantVerifications(bool verified = true, UserId? unproved = null) : IParticipantVerification
{
    /// <inheritdoc />
    public Task<bool> IsVerifiedAsync(UserId participant, CancellationToken cancellationToken = default)
        => Task.FromResult(verified && participant != unproved);
}
