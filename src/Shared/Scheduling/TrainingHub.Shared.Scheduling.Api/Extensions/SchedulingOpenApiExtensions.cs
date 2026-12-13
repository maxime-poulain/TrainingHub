using Microsoft.Extensions.DependencyInjection;

namespace TrainingHub.Shared.Scheduling.Api.Extensions;

/// <summary>
/// Registers the OpenAPI document from the library that declares Scheduling's contracts.
/// </summary>
/// <remarks>
/// The framework's generator describes a contract from the XML documentation it can see from the
/// project that calls <c>AddOpenApi</c>. Called from here, it sees the summaries written on
/// Scheduling's <c>*HttpRequest</c> and <c>*HttpResponse</c> types; called from the host alone,
/// those summaries would not reach the document (ADR 0109).
/// </remarks>
public static class SchedulingOpenApiExtensions
{
    /// <summary>
    /// Registers the document, with the descriptions of Scheduling's contracts.
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <returns>The same collection, so the calls chain.</returns>
    public static IServiceCollection AddSchedulingOpenApi(this IServiceCollection services) =>
        services.AddOpenApi();
}
