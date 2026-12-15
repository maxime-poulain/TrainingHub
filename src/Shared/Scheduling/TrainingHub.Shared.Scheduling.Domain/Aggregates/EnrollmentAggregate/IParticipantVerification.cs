namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

/// <summary>
/// Answers whether a member has proved the address their notices go to.
/// </summary>
/// <remarks>
/// A port beside the enrollment, for the rule it feeds (ADR 0030, ADR 0119): every cancellation,
/// reschedule and receipt about an enrollment is sent to that address, so a member who never proved
/// it does not enroll. Its adapter, in Scheduling's infrastructure, passes the question to the one
/// no context owns. The answer is read from the store, never from the token, so the click counts at
/// once.
/// </remarks>
public interface IParticipantVerification
{
    /// <summary>
    /// Whether the member's account has proved its address.
    /// </summary>
    /// <param name="participant">The member.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns><see langword="true"/> when the address is proven.</returns>
    Task<bool> IsVerifiedAsync(UserId participant, CancellationToken cancellationToken = default);
}
