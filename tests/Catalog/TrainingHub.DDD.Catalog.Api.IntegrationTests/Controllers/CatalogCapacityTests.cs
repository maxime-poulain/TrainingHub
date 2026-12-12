using TrainingHub.DDD.Catalog.Api.IntegrationTests.Fixtures;
using Xunit;

namespace TrainingHub.DDD.Catalog.Api.IntegrationTests.Controllers;

/// <summary>
/// The layered host's run of the shared catalog-capacity assertions.
/// </summary>
[Collection("Api")]
public sealed class CatalogCapacityTests(ApiFactory factory) : CatalogCapacityTest<ApiFactory>(factory);
