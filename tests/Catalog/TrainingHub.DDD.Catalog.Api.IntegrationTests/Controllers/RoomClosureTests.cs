using TrainingHub.DDD.Catalog.Api.IntegrationTests.Fixtures;
using Xunit;

namespace TrainingHub.DDD.Catalog.Api.IntegrationTests.Controllers;

/// <summary>
/// The layered host's run of the shared room-closure assertions.
/// </summary>
[Collection("Api")]
public sealed class RoomClosureTests(ApiFactory factory) : RoomClosureTest<ApiFactory>(factory);
