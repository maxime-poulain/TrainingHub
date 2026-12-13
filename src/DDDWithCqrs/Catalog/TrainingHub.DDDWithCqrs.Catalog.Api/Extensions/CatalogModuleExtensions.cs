using FluentValidation;
using TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainers.Create;
using TrainingHub.DDDWithCqrs.Catalog.Infrastructure.ThirdParty.Mediator;
using TrainingHub.Shared.Catalog.Api.Extensions;
using TrainingHub.Shared.Catalog.Infrastructure.Extensions;
using TrainingHub.Shared.CQS;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace TrainingHub.DDDWithCqrs.Catalog.Api.Extensions;

/// <summary>
/// The one call through which a host takes the Catalog module of the CQRS stack in.
/// </summary>
/// <remarks>
/// The host starts the process and assembles the modules; what a module is made of is the module's
/// to say (ADR 0110). So the dispatchers, the validators, the persistence, the two policies that
/// read the catalog's rows and the document of its contracts are registered here, and the host
/// names none of them. The controllers need no call of their own: the host's
/// <c>AddControllers</c> finds them because it references this assembly.
/// <para>
/// One registration stays in the host, and not by choice: <c>AddMediator</c>. The mediator is
/// written by a source generator that runs in the project calling it and reads the assemblies
/// from the literal text of that call, so the list of assemblies cannot be handed over from here.
/// </para>
/// </remarks>
public static class CatalogModuleExtensions
{
    /// <summary>
    /// Registers everything the Catalog module needs to serve its endpoints.
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <param name="configuration">The host's configuration, read by the module's persistence.</param>
    /// <returns>The same collection, so the calls chain.</returns>
    /// <remarks>
    /// Called before <c>AddApiOpenApi</c> and <c>AddSharedInfrastructure</c>, and the order is not
    /// cosmetic. The catalog's document is registered before the shared library's so the shared one
    /// has the final word on what it declares itself. The catalog's persistence is registered
    /// before the shared infrastructure because the catalog hosts the outbox: that keeps the
    /// delivery worker ahead of the object storage bootstrapper among the hosted services
    /// (ADR 0109).
    /// </remarks>
    public static IServiceCollection AddCatalogModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddCatalogOpenApi();

        services.AddTransient<ICommandDispatcher, MediatorCommandDispatcher>();
        services.AddTransient<IQueryDispatcher, MediatorQueryDispatcher>();

        services.AddCatalogInfrastructure(configuration);

        services.AddValidatorsFromAssembly(typeof(CreateTrainerCommandValidator).Assembly);

        // The two policies only the catalog can decide, beside the account's (ADR 0109).
        services.AddCatalogAuthorization();

        // How much mail one trainer can be made to receive, partitioned by the recipient because
        // behind the proxy every caller wears the same address (ADR 0082).
        services.AddRateLimiter(ContactRateLimiting.Configure);

        return services;
    }
}
