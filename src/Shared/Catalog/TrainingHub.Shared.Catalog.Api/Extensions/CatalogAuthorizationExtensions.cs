using TrainingHub.Shared.Api.Authorization;
using TrainingHub.Shared.Catalog.Api.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace TrainingHub.Shared.Catalog.Api.Extensions;

/// <summary>
/// The authorization policies the Training Catalog module adds to an API host.
/// </summary>
public static class CatalogAuthorizationExtensions
{
    /// <summary>
    /// Registers the two policies only the catalog's own rows can decide, and their handlers.
    /// </summary>
    /// <remarks>
    /// Who owns a training, and whether a trainer is under suspension: both are questions about
    /// the catalog, so the module registers them rather than the shared layer. A requirement and
    /// its handler are registered together for the reason the shared registration gives — a policy
    /// without its handler never succeeds, and nothing says so until a request arrives (ADR 0109).
    /// </remarks>
    public static IServiceCollection AddCatalogAuthorization(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IAuthorizationHandler, TrainingOwnerAuthorizationHandler>();
        services.AddScoped<IAuthorizationHandler, ActiveTrainerAuthorizationHandler>();

        return services.AddAuthorization(options =>
        {
            options.AddPolicy(TrainingOwnerPolicy.Name, policy =>
                policy.Requirements.Add(new TrainingOwnerRequirement()));

            // Named at each write rather than carried by ApiControllerBase: a suspended trainer
            // keeps every read, so a policy on the base would take their own profile and catalog
            // away from them — the alternative ADR 0053 rejected by name.
            options.AddPolicy(ActiveTrainerPolicy.Name, policy =>
                policy.Requirements.Add(new ActiveTrainerRequirement()));
        });
    }
}
