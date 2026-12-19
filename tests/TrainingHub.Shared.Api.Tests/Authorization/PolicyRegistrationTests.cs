using AwesomeAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Api.Identity;
using Xunit;
using TrainingHub.Shared.Api.Authorization;
using TrainingHub.Shared.Api.Extensions;
using TrainingHub.Shared.Application.Queries;

namespace TrainingHub.Shared.Api.Tests.Authorization;

/// <summary>
/// Behavior covered for <c>AddApiAuthorization</c>: the policies both hosts enforce, and
/// what each of them demands.
/// </summary>
/// <remarks>
/// A policy that is never registered is not reported at start-up: ASP.NET Core discovers it is
/// missing when a request arrives at the action that names it, and answers 500. That makes the
/// registration exactly the kind of thing worth asserting away from the wire — and it is the only
/// way to assert <see cref="AdministratorPolicy"/> at all until the first administrative endpoint
/// exists, since a policy nothing carries is never evaluated.
/// </remarks>
public sealed class PolicyRegistrationTests
{
    /// <summary>
    /// The four policies, are all registered.
    /// </summary>
    /// <remarks>
    /// One call registers all five so a host cannot hold some of them, which is what this asserts:
    /// the names, together, from one <c>AddApiAuthorization</c>. The two the catalog decides are
    /// registered by the catalog and asserted beside it (ADR 0109).
    /// </remarks>
    [Fact]
    public async Task TheFivePolicies_AreAllRegistered()
    {
        var provider = PolicyProvider();

        var policies = await Task.WhenAll(
            provider.GetPolicyAsync(VerifiedTrainerPolicy.Name),
            provider.GetPolicyAsync(TrainerPolicy.Name),
            provider.GetPolicyAsync(MemberPolicy.Name),
            provider.GetPolicyAsync(AccountPolicy.Name),
            provider.GetPolicyAsync(AdministratorPolicy.Name));

        policies.Should().NotContainNulls();
    }

    /// <summary>
    /// The administrator policy, demands the administrator role.
    /// </summary>
    /// <remarks>
    /// The role rather than merely "some requirement": the string that reaches
    /// <c>RequireRole</c> is what a token has to carry, and a policy demanding a role nobody is
    /// ever granted refuses everybody — which looks exactly like a policy that works.
    /// </remarks>
    [Fact]
    public async Task TheAdministratorPolicy_DemandsTheAdministratorRole()
    {
        var policy = await PolicyProvider().GetPolicyAsync(AdministratorPolicy.Name);

        policy!.Requirements
            .OfType<RolesAuthorizationRequirement>()
            .SelectMany(requirement => requirement.AllowedRoles)
            .Should().Equal(IdentityRoles.Administrator);
    }

    /// <summary>
    /// The account policy, demands a signed-in caller and nothing else, so an administrator passes
    /// it as a member does (ADR 0160).
    /// </summary>
    [Fact]
    public async Task TheAccountPolicy_DemandsASignedInCallerAlone()
    {
        var policy = await PolicyProvider().GetPolicyAsync(AccountPolicy.Name);

        policy!.Requirements.Should().ContainSingle()
            .Which.Should().BeOfType<DenyAnonymousAuthorizationRequirement>();
    }

    /// <summary>
    /// The trainer policy, demands the trainer claim.
    /// </summary>
    /// <remarks>
    /// The claim and not its value: the policy asks whether the caller is somebody's trainer, and
    /// which trainer they are is the ownership policy's question.
    /// </remarks>
    [Fact]
    public async Task TheTrainerPolicy_DemandsTheTrainerClaim()
    {
        var policy = await PolicyProvider().GetPolicyAsync(TrainerPolicy.Name);

        policy!.Requirements
            .OfType<ClaimsAuthorizationRequirement>()
            .Select(requirement => requirement.ClaimType)
            .Should().Equal(TrainerClaims.TrainerId);
    }

    /// <summary>
    /// The verification policy, carries the handler that decides it.
    /// </summary>
    /// <remarks>
    /// The third policy whose question only the database can answer, and the third that fails
    /// silently without its handler: a requirement nothing decides never succeeds, so the create
    /// door would answer <c>403</c> to every trainer, verified or not (ADR 0090).
    /// </remarks>
    [Fact]
    public void TheVerificationPolicy_CarriesTheHandlerThatDecidesIt() =>
        Services().BuildServiceProvider()
            .GetServices<IAuthorizationHandler>()
            .Should().ContainSingle(handler => handler is VerifiedTrainerAuthorizationHandler);

    /// <summary>
    /// The verification policy, demands a trainer whose address is proven.
    /// </summary>
    [Fact]
    public async Task TheVerificationPolicy_DemandsATrainerWhoseAddressIsProven()
    {
        var policy = await PolicyProvider().GetPolicyAsync(VerifiedTrainerPolicy.Name);

        policy!.Requirements.Should().ContainSingle().Which.Should().BeOfType<VerifiedTrainerRequirement>();
    }

    private sealed class StubAccountVerificationQuery : IAccountVerificationQuery
    {
        public Task<bool> IsVerifiedAsync(Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }

    private static IAuthorizationPolicyProvider PolicyProvider() =>
        Services().BuildServiceProvider().GetRequiredService<IAuthorizationPolicyProvider>();

    /// <remarks>
    /// Logging because <c>AddAuthorization</c>'s own services ask for it, and the handler's
    /// dependencies because resolving <c>IAuthorizationHandler</c> constructs it.
    /// Nothing else of the host is present, which is the point: this asserts the registration and
    /// not a pipeline.
    /// </remarks>
    private static IServiceCollection Services() =>
        new ServiceCollection()
            .AddLogging()
            .AddHttpContextAccessor()
            .AddSingleton<IAccountVerificationQuery, StubAccountVerificationQuery>()
            .AddApiAuthorization();
}
