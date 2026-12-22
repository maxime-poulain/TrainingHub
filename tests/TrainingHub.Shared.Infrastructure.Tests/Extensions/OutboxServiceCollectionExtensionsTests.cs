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
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using Xunit;

namespace TrainingHub.Shared.Infrastructure.Tests.Extensions;

/// <summary>
/// What <c>AddOutbox&lt;TContext, TUnitOfWork&gt;</c> wires, resolved from a container that holds
/// nothing else.
/// </summary>
/// <remarks>
/// The outbox no longer names the context it works over; this registration is the one place that
/// does. So the property worth holding is the one atomicity rests on: the session the outbox is
/// given is the very context instance the scope's unit of work saves through, not a second one
/// (ADR 0002, ADR 0109).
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
            .AddOutbox<OutboxOnlyContext, IUnitOfWork>(configuration)
            .BuildServiceProvider(validateScopes: true);
    }

    /// <summary>A second bounded context's unit of work, as Scheduling's is beside the Catalog's.</summary>
    public interface IOtherUnitOfWork : IUnitOfWork;

    /// <summary>A second bounded context's context, mapping an outbox of its own.</summary>
    public sealed class OtherOutboxContext(DbContextOptions<OtherOutboxContext> options) : DbContext(options)
    {
        /// <inheritdoc />
        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.ApplyOutbox();
    }

    private static ServiceProvider BuildTwoOutboxes() =>
        new ServiceCollection()
            .AddLogging()
            .AddSingleton(TimeProvider.System)
            .AddDbContext<OutboxOnlyContext>(options => options.UseSqlite("DataSource=:memory:"))
            .AddDbContext<OtherOutboxContext>(options => options.UseSqlite("DataSource=:memory:"))
            .AddOutbox<OutboxOnlyContext, IUnitOfWork>(new ConfigurationBuilder().Build())
            .AddOutbox<OtherOutboxContext, IOtherUnitOfWork>(new ConfigurationBuilder().Build())
            .BuildServiceProvider(validateScopes: true);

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
                "the delivery worker scopes the consumers of each message as a request would, and a shared session would share its change tracker");
    }

    /// <summary>
    /// The outbox's ports, resolve to the outbox's own adapters.
    /// </summary>
    [Fact]
    public async Task TheOutboxPorts_ResolveToTheOutboxAdapters()
    {
        await using var provider = Build();
        await using var scope = provider.CreateAsyncScope();

        scope.ServiceProvider.GetRequiredService<IIntegrationEventPublisher<IUnitOfWork>>()
            .Should().BeOfType<OutboxIntegrationEventPublisher<IUnitOfWork>>();
        scope.ServiceProvider.GetRequiredService<IOutboxOperations>()
            .Should().BeOfType<OutboxOperations>();
        provider.GetServices<IHostedService>()
            .Should().ContainSingle(service => service is OutboxDeliveryWorker<OutboxOnlyContext>,
                "a host that registered the outbox and no worker would commit facts nobody delivers");
    }

    /// <summary>
    /// Two outboxes, each get a session, a publisher and a worker of their own, and share the rest.
    /// </summary>
    /// <remarks>
    /// Each bounded context stages its facts in an outbox of its own (ADR 0132). A second
    /// registration must add, never replace: a host whose second context silently took over the
    /// first one's publisher would stage the Catalog's facts where the Catalog's save never looks.
    /// </remarks>
    [Fact]
    public async Task TwoOutboxes_EachGetASessionAPublisherAndAWorkerOfTheirOwn()
    {
        await using var provider = BuildTwoOutboxes();
        await using var scope = provider.CreateAsyncScope();

        var sessions = scope.ServiceProvider.GetServices<OutboxSession>().ToList();

        sessions.Should().HaveCount(2, "the operator surface and the health probe read every outbox of the host");
        sessions[0].Context.Should().BeSameAs(scope.ServiceProvider.GetRequiredService<OutboxOnlyContext>());
        sessions[1].Context.Should().BeSameAs(scope.ServiceProvider.GetRequiredService<OtherOutboxContext>());
        scope.ServiceProvider.GetRequiredService<IIntegrationEventPublisher<IOtherUnitOfWork>>()
            .Should().BeOfType<OutboxIntegrationEventPublisher<IOtherUnitOfWork>>();
        provider.GetServices<IHostedService>()
            .Should().HaveCount(2, "each outbox is drained by a worker of its own")
            .And.ContainSingle(service => service is OutboxDeliveryWorker<OtherOutboxContext>);
        scope.ServiceProvider.GetServices<IOutboxOperations>()
            .Should().ContainSingle("one operator surface covers every outbox");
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
