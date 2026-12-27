using TrainingHub.DDD.Catalog.Api.IntegrationTests.Fixtures;
using Xunit;

namespace TrainingHub.DDD.Catalog.Api.IntegrationTests.Controllers;

/// <summary>
/// The layered host's run of the shared proof that the drafts migration keeps every stored
/// training. The test lives in <see cref="DraftsMigrationTest{TFactory}"/>; the migration is
/// shared, and both hosts apply it on startup.
/// </summary>
[Collection("Api")]
public sealed class DraftsMigrationTests(ApiFactory factory)
    : DraftsMigrationTest<ApiFactory>(factory);
