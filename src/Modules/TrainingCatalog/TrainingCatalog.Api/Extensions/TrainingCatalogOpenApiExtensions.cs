using Microsoft.Extensions.DependencyInjection;

namespace TrainingHub.TrainingCatalog.Api.Extensions;

/// <summary>
/// Lets the OpenAPI document describe the contracts the Training Catalog publishes.
/// </summary>
/// <remarks>
/// The framework's generator describes a contract from its XML documentation, and it reads the
/// documentation of one place only: the project in which <c>AddOpenApi</c> is called, and the
/// projects that one references. The call that configures the document sits in
/// <c>TrainingHub.Shared.Api</c>, below this project, so from there the catalog's contracts are
/// out of sight — each would still be published, from its type, and arrive without a word.
/// <para>
/// So the project that declares contracts registers the document itself. This is a second
/// registration of the same document, and it adds nothing but where it is compiled: at each call
/// the generator contributes the comments visible from that call, and the two registrations
/// together describe every contract by the project that owns it. A second module does the same
/// for its own, without this one or the shared layer hearing of it (ADR 0108).
/// </para>
/// <para>
/// Both hosts call it beside <c>AddApiOpenApi</c>. A host that forgets publishes the catalog's
/// schemas undescribed, which the TestKit's <c>Document_DescribesEverySchemaItPublishes</c>
/// refuses on each of them.
/// </para>
/// </remarks>
public static class TrainingCatalogOpenApiExtensions
{
    /// <summary>
    /// Registers the document from this assembly, so that its contracts carry their descriptions.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection, so the call chains.</returns>
    public static IServiceCollection AddTrainingCatalogOpenApi(this IServiceCollection services) =>
        services.AddOpenApi();
}
