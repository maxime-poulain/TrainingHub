using TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Fixtures;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Controllers;

/// <summary>
/// This host's run of the shared assertions on a member who is nobody's trainer. The tests live in
/// <see cref="MemberTest{TFactory}"/>, so both hosts answer them.
/// </summary>
[Collection("Api")]
public sealed class MemberTests(ApiFactory factory) : MemberTest<ApiFactory>(factory);
