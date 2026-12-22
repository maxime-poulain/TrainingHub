namespace TrainingHub.Shared.Api.Authorization;

/// <summary>
/// The authorization policy guarding what every signed-in account decides about itself, the
/// administrator's included: the caller is signed in, and nothing more.
/// </summary>
/// <remarks>
/// <see cref="MemberPolicy"/> refuses an administrator, because an administrator has no member's
/// doors: no enrollment, no trainer to become, and no erasure of its own (ADR 0051, ADR 0126). Two
/// things are the exception. Its password: whoever holds it must be able to change it, or the only
/// way to replace it would be a database operation (ADR 0160). And the language it is written to
/// in, which the administration's alert reads (ADR 0197, ADR 0206).
/// A policy of its own rather than a bare <c>[Authorize]</c>, so that the door is named, mirrored
/// by the browser, and held by a rule to the two actions it opens.
/// </remarks>
public static class AccountPolicy
{
    /// <summary>
    /// Name under which the policy is registered and referenced from
    /// <c>[Authorize(Policy = ...)]</c>.
    /// </summary>
    public const string Name = "Account";
}
