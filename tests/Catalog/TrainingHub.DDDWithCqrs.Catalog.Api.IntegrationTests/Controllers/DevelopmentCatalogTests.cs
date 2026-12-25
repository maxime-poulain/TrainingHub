using TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Fixtures;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Controllers;

/// <summary>
/// This host's run of the scenarios of <see cref="DevelopmentCatalogTest{TFactory}"/>.
/// </summary>
[Collection("Api")]
public sealed class DevelopmentCatalogTests(ApiFactory factory) : DevelopmentCatalogTest<ApiFactory>(factory);
