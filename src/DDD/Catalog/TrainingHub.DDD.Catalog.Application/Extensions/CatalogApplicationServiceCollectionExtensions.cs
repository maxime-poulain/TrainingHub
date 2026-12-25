using Microsoft.Extensions.DependencyInjection;
using TrainingHub.DDD.Catalog.Application.Services.CatalogServices;
using TrainingHub.DDD.Catalog.Application.Services.DevelopmentServices;
using TrainingHub.DDD.Catalog.Application.Services.OutboxServices;
using TrainingHub.DDD.Catalog.Application.Services.TrainerServices;
using TrainingHub.DDD.Catalog.Application.Services.TrainingServices;

namespace TrainingHub.DDD.Catalog.Application.Extensions;

/// <summary>
/// Registers what the application layer of the layered Catalog is made of.
/// </summary>
/// <remarks>
/// A layer registers its own services and no other layer's (ADR 0111): the application services
/// are declared in this project, so this is where they are registered. The module's one call,
/// <c>AddCatalogModule</c>, calls this method and names none of them.
/// </remarks>
public static class CatalogApplicationServiceCollectionExtensions
{
    /// <summary>
    /// Registers the application services of the Catalog.
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <returns>The same collection, so the calls chain.</returns>
    public static IServiceCollection AddCatalogApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddTransient<ITrainingApplicationService, TrainingApplicationService>();
        services.AddTransient<ITrainerApplicationService, TrainerApplicationService>();

        // The two application services that drive no aggregate: one reads the search index through
        // the query half of that context's published language (ADR 0059), the other reads and
        // requeues the platform's own delivery table (ADR 0061).
        services.AddTransient<ICatalogApplicationService, CatalogApplicationService>();
        services.AddTransient<IDevelopmentCatalogApplicationService, DevelopmentCatalogApplicationService>();
        services.AddTransient<IOutboxApplicationService, OutboxApplicationService>();

        return services;
    }
}
