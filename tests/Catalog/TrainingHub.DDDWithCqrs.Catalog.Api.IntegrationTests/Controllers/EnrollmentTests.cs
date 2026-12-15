using TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Fixtures;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Controllers;

/// <summary>
/// This host's run of the shared assertions on enrolling in a session. The tests live in
/// <see cref="EnrollmentTest{TFactory}"/>, so both hosts answer them.
/// </summary>
[Collection("Api")]
public sealed class EnrollmentTests(ApiFactory factory) : EnrollmentTest<ApiFactory>(factory);
