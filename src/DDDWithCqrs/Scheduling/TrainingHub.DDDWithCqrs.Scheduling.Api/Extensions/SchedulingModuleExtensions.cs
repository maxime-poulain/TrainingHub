using Microsoft.Extensions.DependencyInjection;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Extensions;

/// <summary>
/// The one call through which a host takes the Scheduling module of the CQRS stack in.
/// </summary>
/// <remarks>
/// The host starts the process and assembles the modules; what a module is made of is the module's
/// to say (ADR 0110). The seam exists before the module has anything to register, so the host's
/// composition does not change on the day Scheduling gets its model.
/// </remarks>
public static class SchedulingModuleExtensions
{
    /// <summary>
    /// Registers everything the Scheduling module needs to serve its endpoints: nothing yet.
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <returns>The same collection, so the calls chain.</returns>
    public static IServiceCollection AddSchedulingModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services;
    }
}
