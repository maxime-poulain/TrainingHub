using TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Fixtures;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Controllers;

/// <summary>
/// This host's run of the shared assertions on the attendance sheet of a day. The tests live in
/// <see cref="AttendanceTest{TFactory}"/>, so both hosts answer them.
/// </summary>
[Collection("Api")]
public sealed class AttendanceTests(ApiFactory factory) : AttendanceTest<ApiFactory>(factory);
