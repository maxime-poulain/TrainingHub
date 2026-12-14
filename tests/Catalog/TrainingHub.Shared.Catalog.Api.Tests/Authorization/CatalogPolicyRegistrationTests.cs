using AwesomeAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Api.Authorization;
using TrainingHub.Shared.Catalog.Api.Authorization;
using TrainingHub.Shared.Catalog.Api.Extensions;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Catalog.Application.Queries;
using Xunit;

namespace TrainingHub.Shared.Catalog.Api.Tests.Authorization;

/// <summary>
/// Behavior covered for <c>AddCatalogAuthorization</c>: the two policies only the
/// catalog's own rows can decide, and the handlers that decide them.
/// </summary>
/// <remarks>
/// A policy that is never registered is not reported at start-up: ASP.NET Core discovers it is
/// missing when a request arrives at the action that names it, and answers 500. These two are
/// registered by the module rather than by the shared layer, so they are asserted against the
/// module's registration alone — a host that forgot the call would lose exactly these (ADR 0109).
/// </remarks>
public sealed class CatalogPolicyRegistrationTests
{
    /// <summary>
    /// The two policies, are both registered.
    /// </summary>
    [Fact]
    public async Task TheTwoPolicies_AreBothRegistered()
    {
        var provider = PolicyProvider();

        var policies = await Task.WhenAll(
            provider.GetPolicyAsync(TrainingOwnerPolicy.Name),
            provider.GetPolicyAsync(ActiveTrainerPolicy.Name));

        policies.Should().NotContainNulls();
    }

    /// <summary>
    /// The ownership policy, carries the handler that decides it.
    /// </summary>
    /// <remarks>
    /// The half a policy cannot state about itself. Its requirement is empty by design — ownership
    /// is a database question — so the policy is worth nothing without the handler, and the two are
    /// registered by one call precisely so neither can arrive alone.
    /// </remarks>
    [Fact]
    public void TheOwnershipPolicy_CarriesTheHandlerThatDecidesIt() =>
        Services().BuildServiceProvider()
            .GetServices<IAuthorizationHandler>()
            .Should().ContainSingle(handler => handler is TrainingOwnerAuthorizationHandler);

    /// <summary>
    /// The standing policy, carries the handler that decides it.
    /// </summary>
    /// <remarks>
    /// The second policy whose question only the database can answer, and the second that fails
    /// silently without its handler: a requirement nothing decides never succeeds, so every write of
    /// the trainer surface would answer <c>403</c> to everybody (ADR 0053).
    /// </remarks>
    [Fact]
    public void TheStandingPolicy_CarriesTheHandlerThatDecidesIt() =>
        Services().BuildServiceProvider()
            .GetServices<IAuthorizationHandler>()
            .Should().ContainSingle(handler => handler is ActiveTrainerAuthorizationHandler);

    /// <summary>
    /// The standing policy, demands a trainer who is not suspended.
    /// </summary>
    [Fact]
    public async Task TheStandingPolicy_DemandsATrainerWhoIsNotSuspended()
    {
        var policy = await PolicyProvider().GetPolicyAsync(ActiveTrainerPolicy.Name);

        policy!.Requirements.Should().ContainSingle().Which.Should().BeOfType<ActiveTrainerRequirement>();
    }

    private sealed class StubTrainerStandingQuery : ITrainerStandingQuery
    {
        public Task<bool> IsSuspendedAsync(Guid trainerId, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }

    private sealed class StubTrainingOwnerQuery : ITrainingOwnerQuery
    {
        public Task<Guid?> GetOwnerIdAsync(Guid trainingId, CancellationToken cancellationToken = default) =>
            Task.FromResult<Guid?>(null);
    }

    private static IAuthorizationPolicyProvider PolicyProvider() =>
        Services().BuildServiceProvider().GetRequiredService<IAuthorizationPolicyProvider>();

    /// <remarks>
    /// Logging because <c>AddAuthorization</c>'s own services ask for it, and the handlers'
    /// dependencies because resolving <c>IAuthorizationHandler</c> constructs them.
    /// </remarks>
    private static IServiceCollection Services() =>
        new ServiceCollection()
            .AddLogging()
            .AddHttpContextAccessor()
            .AddSingleton<ITrainingOwnerQuery, StubTrainingOwnerQuery>()
            .AddSingleton<ITrainerStandingQuery, StubTrainerStandingQuery>()
            .AddCatalogAuthorization();
}
