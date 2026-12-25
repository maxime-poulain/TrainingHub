using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TrainingHub.Shared.Api.Development;

namespace TrainingHub.Shared.Api.Extensions;

/// <summary>
/// Keeps the development endpoints out of every host that is not a developer's (ADR 0219).
/// </summary>
public static class DevelopmentOnlyExtensions
{
    /// <summary>
    /// Removes the <see cref="DevelopmentOnlyAttribute"/> controllers outside Development.
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <returns>The same collection, so the calls chain.</returns>
    /// <remarks>
    /// They are also removed while the OpenAPI document is produced, so that a development tool
    /// never becomes a method of the published client. A developer still finds them in Scalar.
    /// </remarks>
    public static IServiceCollection AddDevelopmentOnlyControllers(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<MvcOptions>().Configure<IHostEnvironment>((options, environment) =>
        {
            if (!environment.IsDevelopment() || OpenApiDocumentGeneration.IsInProgress())
            {
                options.Conventions.Add(new DevelopmentOnlyControllersConvention());
            }
        });

        return services;
    }
}
