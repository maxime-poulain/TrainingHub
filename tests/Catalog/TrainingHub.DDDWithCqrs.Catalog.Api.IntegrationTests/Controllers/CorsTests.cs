using TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Fixtures;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Controllers;

/// <summary>
/// The CQRS host's run of the shared assertions on the CORS policy. The tests live in
/// <see cref="CorsTest{TFactory}"/>; running them on both hosts is what makes "the two hosts serve
/// the same API" something other than a sentence in a README.
/// </summary>
[Collection("Api")]
public sealed class CorsTests(ApiFactory factory) : CorsTest<ApiFactory>(factory);
