using TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Fixtures;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Controllers;

/// <summary>
/// The CQRS host's run of the shared room-closure assertions.
/// </summary>
[Collection("Api")]
public sealed class RoomClosureTests(ApiFactory factory) : RoomClosureTest<ApiFactory>(factory);
