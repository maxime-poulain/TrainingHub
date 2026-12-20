using TrainingHub.DDD.Catalog.Api.IntegrationTests.Fixtures;
using Xunit;

namespace TrainingHub.DDD.Catalog.Api.IntegrationTests.Controllers;

/// <summary>
/// The layered host's run of the shared trainer calendar assertions.
/// </summary>
[Collection("Api")]
public sealed class TrainerCalendarTests(ApiFactory factory) : TrainerCalendarTest<ApiFactory>(factory);
