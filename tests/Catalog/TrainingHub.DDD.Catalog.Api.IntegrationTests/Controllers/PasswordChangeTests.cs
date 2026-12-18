using TrainingHub.DDD.Catalog.Api.IntegrationTests.Fixtures;
using Xunit;

namespace TrainingHub.DDD.Catalog.Api.IntegrationTests.Controllers;

/// <summary>
/// The layered host's copy of the password-change proofs. The tests live in
/// <see cref="PasswordChangeTest{TFactory}"/>; the action itself is shared code in
/// <c>Shared.Api</c>, so what this derivation buys is the whole pipeline around it — routing,
/// binding, the outbox worker and the mail actually leaving — on this host.
/// </summary>
[Collection("Api")]
public sealed class PasswordChangeTests(ApiFactory factory) : PasswordChangeTest<ApiFactory>(factory);
