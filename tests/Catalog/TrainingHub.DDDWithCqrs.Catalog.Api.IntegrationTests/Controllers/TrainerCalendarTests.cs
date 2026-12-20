using TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Fixtures;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Controllers;

/// <summary>
/// The CQRS host's run of the shared trainer calendar assertions.
/// </summary>
[Collection("Api")]
public sealed class TrainerCalendarTests(ApiFactory factory) : TrainerCalendarTest<ApiFactory>(factory);
