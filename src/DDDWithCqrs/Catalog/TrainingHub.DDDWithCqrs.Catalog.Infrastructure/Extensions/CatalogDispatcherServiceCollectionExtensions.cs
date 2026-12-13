using Microsoft.Extensions.DependencyInjection;
using TrainingHub.DDDWithCqrs.Catalog.Infrastructure.ThirdParty.Mediator;
using TrainingHub.Shared.CQS;

namespace TrainingHub.DDDWithCqrs.Catalog.Infrastructure.Extensions;

/// <summary>
/// Registers what the infrastructure of the CQRS Catalog adds to the shared persistence.
/// </summary>
/// <remarks>
/// A layer registers its own services and no other layer's (ADR 0111): the two dispatchers are the
/// adapters this project declares over the mediator, so this is where they are registered. The
/// persistence both stacks share is registered by its own project, through
/// <c>AddCatalogInfrastructure</c>.
/// </remarks>
public static class CatalogDispatcherServiceCollectionExtensions
{
    /// <summary>
    /// Registers the command dispatcher and the query dispatcher.
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <returns>The same collection, so the calls chain.</returns>
    public static IServiceCollection AddCatalogDispatchers(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddTransient<ICommandDispatcher, MediatorCommandDispatcher>();
        services.AddTransient<IQueryDispatcher, MediatorQueryDispatcher>();

        return services;
    }
}
