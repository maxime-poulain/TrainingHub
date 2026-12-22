using Microsoft.AspNetCore.Authorization;

namespace TrainingHub.Blazor.Client.Authorization;

/// <summary>
/// The authorization policies this browser evaluates against the session cookie's identity.
/// </summary>
/// <remarks>
/// Three policies, and each is a mirror rather than an invention: the API refuses the trainer surface
/// to a caller whose token carries no <see cref="SessionClaims.TrainerId"/>, its member surface to
/// an administrator, and one's own password and language to a caller who is not signed in. The browser asks the
/// same questions of the same claims, under the same names, so the two can never drift into two
/// notions of what a trainer or a member is (ADR 0051, ADR 0078, ADR 0126, ADR 0160, ADR 0206). Both hosts
/// that render components register them through <see cref="AddTo"/>, so the prerendered pass and
/// the interactive one agree.
/// <para>
/// Asking it here changes nothing about who may call what. The API is still the only thing that
/// decides, and it still answers <c>403</c> to an administrator whatever this browser renders
/// (ADR 0057). What the mirror buys is that the doors offered are the doors that open, and that a
/// call certain to be refused is never made.
/// </para>
/// </remarks>
public static class SessionPolicies
{
    /// <summary>
    /// Name of the policy demanding that the caller be somebody's trainer.
    /// </summary>
    /// <remarks>
    /// Character for character the API's own <c>TrainerPolicy.Name</c>, which is what the rule
    /// defending ADR 0078 checks.
    /// </remarks>
    public const string Trainer = "Trainer";

    /// <summary>
    /// Name of the policy demanding that the caller be a member: signed in, and not an
    /// administrator.
    /// </summary>
    /// <remarks>
    /// Character for character the API's own <c>MemberPolicy.Name</c> (ADR 0126).
    /// </remarks>
    public const string Member = "Member";

    /// <summary>
    /// Name of the policy demanding only that the caller be signed in, whoever they are: the door
    /// to one's own password, which an administrator shares with the members. The API guards the
    /// account's language with it too, and no page does: the selector is offered to visitors.
    /// </summary>
    /// <remarks>
    /// Character for character the API's own <c>AccountPolicy.Name</c> (ADR 0160, ADR 0206).
    /// </remarks>
    public const string Account = "Account";

    /// <summary>
    /// Registers the three policies, the way the API decides them.
    /// </summary>
    /// <param name="options">The authorization options of the host rendering the components.</param>
    public static void AddTo(AuthorizationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.AddPolicy(Trainer, policy => policy.RequireClaim(SessionClaims.TrainerId));
        options.AddPolicy(Member, policy => policy
            .RequireAuthenticatedUser()
            .RequireAssertion(context => !context.User.IsInRole(SessionRoles.Administrator)));
        options.AddPolicy(Account, policy => policy.RequireAuthenticatedUser());
    }
}
