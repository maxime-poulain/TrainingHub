using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Outbox;
using TrainingHub.Shared.Infrastructure.Extensions;
using TrainingHub.Shared.Infrastructure.Outbox;
using TrainingHub.Shared.Infrastructure.Tests.Outbox;
using Xunit;

namespace TrainingHub.Shared.Infrastructure.Tests.Extensions;

/// <summary>
/// What <c>AddOutbox&lt;TContext&gt;</c> wires, resolved from a container that holds nothing else.
/// </summary>
/// <remarks>
/// The outbox no longer names the context it works over; this registration is the one place that
/// does. So the property worth holding is the one atomicity rests on: the session the outbox is
/// given is the very context instance the scope's unit of work saves through, not a second one
/// (ADR 0002, ADR 0108).
/// </remarks>
public sealed class OutboxServiceCollectionExtensionsTests
{
    private static ServiceProvider Build(Dictionary<string, string?>? settings = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings ?? []).Build();

        return new ServiceCollection()
            .AddLogging()
            .AddSingleton(TimeProvider.System)
            .AddDbContext<OutboxOnlyContext>(options => options.UseSqlite("DataSource=:memory:"))
            .AddOutbox<OutboxOnlyContext>(configuration)
            .BuildServiceProvider(validateScopes: true);
    }

    /// <summary>
    /// The session, wraps the context the scope itself resolves.
    /// </summary>
    [Fact]
    public async Task TheSession_WrapsTheContextTheScopeItselfResolves()
    {
        await using var provider = Build();
        await using var scope = provider.CreateAsyncScope();

        var session = scope.ServiceProvider.GetRequiredService<OutboxSession>();

        session.Context.Should().BeSameAs(
            scope.ServiceProvider.GetRequiredService<OutboxOnlyContext>(),
            "a fact staged through another instance would not be written by the save that commits the change");
    }

    /// <summary>
    /// Two scopes, get two sessions.
    /// </summary>
    [Fact]
    public async Task TwoScopes_GetTwoSessions()
    {
        await using var provider = Build();
        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();

        first.ServiceProvider.GetRequiredService<OutboxSession>().Context
            .Should().NotBeSameAs(
                second.ServiceProvider.GetRequiredService<OutboxSession>().Context,
                "the delivery worker scopes each batch as a request would, and a shared session would share its change tracker");
    }

    /// <summary>
    /// The outbox's ports, resolve to the outbox's own adapters.
    /// </summary>
    [Fact]
    public async Task TheOutboxPorts_ResolveToTheOutboxAdapters()
    {
        await using var provider = Build();
        await using var scope = provider.CreateAsyncScope();

        scope.ServiceProvider.GetRequiredService<IIntegrationEventPublisher>()
            .Should().BeOfType<OutboxIntegrationEventPublisher>();
        scope.ServiceProvider.GetRequiredService<IOutboxOperations>()
            .Should().BeOfType<OutboxOperations>();
        provider.GetServices<IHostedService>()
            .Should().ContainSingle(service => service is OutboxDeliveryWorker,
                "a host that registered the outbox and no worker would commit facts nobody delivers");
    }

    /// <summary>
    /// A non-positive knob, is refused when the options are read.
    /// </summary>
    [Fact]
    public async Task ANonPositiveKnob_IsRefusedWhenTheOptionsAreRead()
    {
        await using var provider = Build(new Dictionary<string, string?> { ["Outbox:BatchSize"] = "0" });

        var read = () => provider.GetRequiredService<IOptions<OutboxOptions>>().Value;

        read.Should().Throw<OptionsValidationException>().WithMessage("*BatchSize*");
    }

    /// <summary>
    /// A session, refuses a missing context.
    /// </summary>
    [Fact]
    public void ASession_RefusesAMissingContext()
    {
        var build = () => new OutboxSession(null!);

        build.Should().Throw<ArgumentNullException>();
    }
}
