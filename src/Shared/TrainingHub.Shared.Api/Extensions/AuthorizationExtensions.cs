using TrainingHub.Shared.Api.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Api.Authorization;

namespace TrainingHub.Shared.Api.Extensions;

/// <summary>
/// The authorization policies every module's surface relies on.
/// </summary>
public static class AuthorizationExtensions
{
    /// <summary>
    /// Registers the four policies that speak about the caller's account, and the handler one of
    /// them needs.
    /// </summary>
    /// <remarks>
    /// Registering a requirement and its handler together is the point: a policy without its
    /// handler never succeeds, and a handler without its policy is never consulted.
    /// <para>
    /// These three are decided from the account alone — whether its token carries a trainer,
    /// whether it holds the administrator role, whether it has proven its address — which is why
    /// they are shared. The two that need a module's own rows to answer, who owns a training and
    /// whether a trainer is under suspension, are registered by that module. Both API hosts call
    /// both registrations, and a rule holds them to it, so a host cannot end up with half of the
    /// five policies (ADR 0109).
    /// </para>
    /// </remarks>
    public static IServiceCollection AddApiAuthorization(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IAuthorizationHandler, VerifiedTrainerAuthorizationHandler>();

        // One handler of results for every policy of the host, whichever module registered it: a
        // refusal on ownership leaves as not found, every other one as the framework answers it
        // (ADR 0152).
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, OwnershipConcealingResultHandler>();

        return services.AddAuthorization(options =>
        {
            // Named at exactly one action — creating a training — because that is the only door
            // verification guards: an unverified trainer can never already own a training, so
            // every other write is out of their reach by construction (ADR 0090).
            options.AddPolicy(VerifiedTrainerPolicy.Name, policy =>
                policy.Requirements.Add(new VerifiedTrainerRequirement()));

            // The trainer surface, carried by ApiControllerBase rather than named at each action:
            // an account with no trainer — an administrator — must meet a 403 and not the 500 that
            // reading an absent claim would produce. See TrainerPolicy for why the refusal belongs
            // here and not in ICurrentUserService.
            options.AddPolicy(TrainerPolicy.Name, policy =>
                policy.RequireClaim(TrainerClaims.TrainerId));

            // The member surface: any signed-in account but an administrator's (ADR 0126). Asked
            // of the role claim rather than of a claim of its own, so the accounts registered
            // before members existed need nothing written to be members.
            options.AddPolicy(MemberPolicy.Name, policy =>
                policy.RequireAuthenticatedUser()
                    .RequireAssertion(context => !context.User.IsInRole(IdentityRoles.Administrator)));

            // Every signed-in account's own password and language, the administrator's included: the
            // two doors an administrator shares with the members (ADR 0160, ADR 0206).
            options.AddPolicy(AccountPolicy.Name, policy => policy.RequireAuthenticatedUser());

            options.AddPolicy(AdministratorPolicy.Name, policy =>
                policy.RequireRole(IdentityRoles.Administrator));
        });
    }
}
