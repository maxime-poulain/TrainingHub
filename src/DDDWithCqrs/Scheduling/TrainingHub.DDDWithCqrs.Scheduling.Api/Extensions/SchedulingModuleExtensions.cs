using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Extensions;
using TrainingHub.Shared.Scheduling.Api.Extensions;
using TrainingHub.Shared.Scheduling.Infrastructure.Extensions;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Extensions;

/// <summary>
/// The one call through which a host takes the Scheduling module of the CQRS stack in.
/// </summary>
/// <remarks>
/// The host starts the process and assembles the modules; what a module is made of is the module's
/// to say (ADR 0110). Each layer registers what it declares and this call registers nothing of
/// another layer (ADR 0111): it calls the application layer's, for the validators of its commands and queries,
/// and the persistence both stacks share, then registers what belongs to the API layer itself —
/// the document of its contracts. The controllers need no call of their own: the host's
/// <c>AddControllers</c> finds them because it references this assembly.
/// <para>
/// The command and query handlers are not registered here, and not by choice: the mediator is
/// written by a source generator that runs in the host and reads the assemblies from the literal
/// text of its own call. The two dispatchers the controllers inject belong to the process rather
/// than to a context, and are registered where they are declared today, by the Catalog's module.
/// </para>
/// </remarks>
public static class SchedulingModuleExtensions
{
    /// <summary>
    /// Registers everything the Scheduling module needs to serve its endpoints.
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <param name="configuration">The host's configuration, for the connection string.</param>
    /// <returns>The same collection, so the calls chain.</returns>
    public static IServiceCollection AddSchedulingModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSchedulingOpenApi();
        services.AddCommitmentCalendarFile();

        services.AddSchedulingApplication();
        services.AddSchedulingInfrastructure(configuration);

        return services;
    }
}
