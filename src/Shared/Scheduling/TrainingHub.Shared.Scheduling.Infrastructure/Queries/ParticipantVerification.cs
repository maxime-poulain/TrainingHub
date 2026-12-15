using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>
/// Scheduling's answer to <see cref="IParticipantVerification"/>: the question passed on to the one
/// no context owns.
/// </summary>
/// <remarks>
/// The enrollment asks in its own words, with the account it names; the Identity store answers
/// through <see cref="IAccountVerificationQuery"/>. This adapter translates an identifier and
/// nothing else: whether an unverified member may enroll stays the enrollment's decision
/// (ADR 0119, ADR 0127).
/// </remarks>
/// <param name="accountVerificationQuery">Whether an account proved its address.</param>
public sealed class ParticipantVerification(IAccountVerificationQuery accountVerificationQuery) : IParticipantVerification
{
    /// <inheritdoc />
    public Task<bool> IsVerifiedAsync(UserId participant, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(participant);

        return accountVerificationQuery.IsVerifiedAsync(participant.Value, cancellationToken);
    }
}
