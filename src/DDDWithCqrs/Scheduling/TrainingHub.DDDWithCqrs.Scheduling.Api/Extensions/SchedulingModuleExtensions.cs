using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Scheduling.Infrastructure.Extensions;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Extensions;

/// <summary>
/// The one call through which a host takes the Scheduling module of the CQRS stack in.
/// </summary>
/// <remarks>
/// The host starts the process and assembles the modules; what a module is made of is the module's
/// to say (ADR 0110). Each layer registers what it declares and this call registers nothing of
/// another layer: it calls each of them (ADR 0111). Today one layer has something to register, the
/// persistence both stacks share.
/// </remarks>
public static class SchedulingModuleExtensions
{
    /// <summary>
    /// Registers everything the Scheduling module is made of: its persistence, for now.
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <param name="configuration">The host's configuration, for the connection string.</param>
    /// <returns>The same collection, so the calls chain.</returns>
    public static IServiceCollection AddSchedulingModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSchedulingInfrastructure(configuration);

        return services;
    }
}
