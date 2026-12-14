using TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Fixtures;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Controllers;

/// <summary>
/// The CQRS host's run of the shared training-session assertions.
/// </summary>
[Collection("Api")]
public sealed class TrainingSessionTests(ApiFactory factory) : TrainingSessionTest<ApiFactory>(factory);
