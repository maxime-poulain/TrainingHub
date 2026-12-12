using TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Fixtures;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Controllers;

/// <summary>
/// The CQRS host's run of the shared proof that the topics migration loses nothing. The test
/// lives in <see cref="TopicsMigrationTest{TFactory}"/>; the migration is shared, and both hosts
/// apply it on startup.
/// </summary>
[Collection("Api")]
public sealed class TopicsMigrationTests(ApiFactory factory)
    : TopicsMigrationTest<ApiFactory>(factory);
