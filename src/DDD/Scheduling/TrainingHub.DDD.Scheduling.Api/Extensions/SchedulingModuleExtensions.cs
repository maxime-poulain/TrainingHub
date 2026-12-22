using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.DDD.Scheduling.Application.Extensions;
using TrainingHub.Shared.Scheduling.Api.Extensions;
using TrainingHub.Shared.Scheduling.Infrastructure.Extensions;

namespace TrainingHub.DDD.Scheduling.Api.Extensions;

/// <summary>
/// The one call through which a host takes the Scheduling module of the layered stack in.
/// </summary>
/// <remarks>
/// The host starts the process and assembles the modules; what a module is made of is the module's
/// to say (ADR 0110). Each layer registers what it declares and this call registers nothing of
/// another layer (ADR 0111): it calls the application layer's, for its application services,
/// and the persistence both stacks share, then registers what belongs to the API layer itself —
/// the document of its contracts. The controllers need no call of their own: the host's
/// <c>AddControllers</c> finds them because it references this assembly.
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
