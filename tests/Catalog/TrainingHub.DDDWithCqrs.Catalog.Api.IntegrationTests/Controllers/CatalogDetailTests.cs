using TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Fixtures;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Controllers;

/// <summary>
/// This host's run of the shared assertions on the catalog's reading of one training. The tests
/// live in <see cref="CatalogDetailTest{TFactory}"/>.
/// </summary>
[Collection("Api")]
public sealed class CatalogDetailTests(ApiFactory factory) : CatalogDetailTest<ApiFactory>(factory);
