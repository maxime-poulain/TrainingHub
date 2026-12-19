namespace TrainingHub.Shared.Api.Authorization;

/// <summary>
/// The authorization policy guarding what every signed-in account does with its own credential,
/// the administrator's included: the caller is signed in, and nothing more.
/// </summary>
/// <remarks>
/// <see cref="MemberPolicy"/> refuses an administrator, because an administrator has no member's
/// doors: no enrollment, no trainer to become, and no erasure of its own (ADR 0051, ADR 0126). Its
/// password is the exception. Whoever holds it must be able to change it, or the only way to
/// replace a known or leaked administrator's password would be a database operation (ADR 0160).
/// A policy of its own rather than a bare <c>[Authorize]</c>, so that the door is named, mirrored
/// by the browser, and held by a rule to the one action it opens.
/// </remarks>
public static class AccountPolicy
{
    /// <summary>
    /// Name under which the policy is registered and referenced from
    /// <c>[Authorize(Policy = ...)]</c>.
    /// </summary>
    public const string Name = "Account";
}
