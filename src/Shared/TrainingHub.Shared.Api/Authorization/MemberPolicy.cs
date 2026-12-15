namespace TrainingHub.Shared.Api.Authorization;

/// <summary>
/// The authorization policy guarding what any member does with their own account: the caller is
/// signed in, and is not an administrator.
/// </summary>
/// <remarks>
/// An account is a member first, and a trainer only if it chose to be one (ADR 0126). Stating a
/// language, asking for the verification link again, reading one's own account and leaving it are a
/// member's, so they ask for this rather than for <see cref="TrainerPolicy"/>, which a member who
/// offers no training would fail. An administrator is an account provisioned by hand (ADR 0051)
/// and is refused here as <see cref="TrainerPolicy"/> refused it: it leaves by hand, and its
/// preferences are nobody's business but the operator's.
/// </remarks>
public static class MemberPolicy
{
    /// <summary>
    /// Name under which the policy is registered and referenced from
    /// <c>[Authorize(Policy = ...)]</c>.
    /// </summary>
    public const string Name = "Member";
}
