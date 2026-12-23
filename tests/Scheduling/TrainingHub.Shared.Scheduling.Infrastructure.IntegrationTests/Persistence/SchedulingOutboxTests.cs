using System.Collections.Concurrent;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Infrastructure.Outbox;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// Scheduling's own outbox against a real SQL Server: a fact staged by Scheduling's save, in
/// Scheduling's schema, and claimed from there by the one statement written in SQL (ADR 0132).
/// </summary>
/// <remarks>
/// What SQLite cannot say: the claim is an <c>UPDATE … OUTPUT</c> under <c>READPAST</c>, and the
/// table it names is now read from the context's model, schema included. A claim that still named
/// the default schema would find no table here, or the Catalog's.
/// </remarks>
public sealed class SchedulingOutboxTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    /// <summary>
    /// A fact staged through Scheduling's unit of work, is written to its schema and claimed from it.
    /// </summary>
    [Fact]
    public async Task AFactStagedThroughSchedulingsUnitOfWork_IsWrittenToItsSchema_AndClaimedFromIt()
    {
        var fact = new TrainingSessionCanceledIntegrationEvent(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "BelowMinimum", true, DateTimeOffset.UtcNow);

        await using (var scope = database.OpenScope())
        {
            await scope.ServiceProvider.GetRequiredService<IIntegrationEventPublisher<ISchedulingUnitOfWork>>()
                .PublishAsync(fact);
            await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        }

        await using (var scope = database.OpenScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
            var claimed = await new OutboxProcessor(
                    new OutboxSession(context),
                    (_, _, _) => Task.FromResult(new DispatchOutcome([], [])),
                    TimeProvider.System,
                    Options.Create(new OutboxOptions()),
                    NullLogger<OutboxProcessor>.Instance)
                .ProcessBatchAsync("scheduling-outbox-test", CancellationToken.None);

            claimed.Should().BeGreaterThanOrEqualTo(1, "the fact sits in Scheduling's own table, where the claim looks");

            var stored = await context.Set<OutboxMessage>()
                .AsNoTracking()
                .SingleAsync(message => message.Payload.Contains(fact.TrainingSessionId.ToString()));
            stored.Name.Should().Be("TrainingSessionCanceled");
            stored.ProcessedOnUtc.Should().NotBeNull("a fact no consumer is registered for in this suite is settled at once");
        }
    }

    /// <summary>
    /// A consumer that loses a race on the outbox's own session, costs its message one recorded
    /// attempt and leaves the ledger of its neighbor.
    /// </summary>
    [Fact]
    public async Task AConsumerThatLosesARace_CostsItsMessageOneRecordedAttempt()
    {
        var session = await GivenASessionAsync();
        var lost = await GivenAFactAboutAsync(session);

        await DeliverUntilAsync(async context => (await MessageOfAsync(context, lost)).Attempts > 0);

        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var message = await MessageOfAsync(context, lost);
        message.Attempts.Should().Be(1, "a lost race is a failed attempt, and the envelope records it (ADR 0034)");
        message.ProcessedOnUtc.Should().BeNull("one consumer is still owed the fact");
        message.Error.Should().Contain("Test.ChangesTheMinimum");
        message.NextAttemptOnUtc.Should().NotBeNull("the retry is scheduled rather than left to the lease");
        (await context.Set<OutboxMessageConsumer>().AsNoTracking()
                .Where(delivery => delivery.MessageId == message.Id)
                .Select(delivery => delivery.ConsumerName)
                .ToListAsync())
            .Should().Equal(["Test.AlwaysDelivers"], "the neighbor delivered, so the retry must skip it");
        (await context.TrainingSessions.AsNoTracking().SingleAsync(stored => stored.Id == session))
            .MinimumParticipants.Should().Be(Rival.Minimum, "the consumer that lost overwrites nothing of what the rival committed");
    }

    /// <summary>
    /// The next message of the batch, is delivered on its first attempt even though it changes the
    /// session the race was lost over: it inherits nothing of the failed consumer's changes.
    /// </summary>
    [Fact]
    public async Task AMessageBehindALostRace_IsDeliveredOnItsFirstAttempt()
    {
        var session = await GivenASessionAsync();
        await GivenAFactAboutAsync(session);
        var next = await GivenAFactAboutAsync(session);

        await DeliverUntilAsync(async context => await MessageOfAsync(context, next) is not { ProcessedOnUtc: null, Attempts: 0 });

        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var message = await MessageOfAsync(context, next);
        message.ProcessedOnUtc.Should().NotBeNull("a neighbor's lost race holds back no other message of the batch");
        message.Attempts.Should().Be(0);
        (await context.TrainingSessions.AsNoTracking().SingleAsync(stored => stored.Id == session))
            .MinimumParticipants.Should().Be(ChangesTheMinimum.Minimum);
    }

    /// <summary>
    /// A consumer that times out, costs its message one recorded attempt, and the worker goes on to
    /// the next message.
    /// </summary>
    [Fact]
    public async Task AConsumerThatTimesOut_CostsItsMessageOneRecordedAttempt_AndTheNextIsDelivered()
    {
        var session = await GivenASessionAsync();
        var timedOut = await GivenAFactAboutAsync(session);
        var next = await GivenAFactAboutAsync(session);

        await DeliverUntilAsync(
            services => services.AddSingleton<IIntegrationEventHandler<TrainingSessionCanceledIntegrationEvent>>(new TimesOut(timedOut)),
            async context => (await MessageOfAsync(context, next)).ProcessedOnUtc is not null);

        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var message = await MessageOfAsync(context, timedOut);
        message.Attempts.Should().Be(1, "a dependency that never answered is a failed attempt like any other");
        message.ProcessedOnUtc.Should().BeNull("its consumer is still owed the fact");
        message.Error.Should().Contain("Test.TimesOut");
        message.NextAttemptOnUtc.Should().NotBeNull("the retry is scheduled rather than left to the lease");
        (await MessageOfAsync(context, next)).ProcessedOnUtc.Should().NotBeNull("the worker survives a consumer's timeout");
    }

    /// <summary>
    /// A dispatch that times out before any consumer runs, is recorded on the envelope.
    /// </summary>
    [Fact]
    public async Task ADispatchThatTimesOut_IsRecordedOnTheEnvelope()
    {
        var training = await GivenAFactAboutAsync(await GivenASessionAsync());

        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        await new OutboxProcessor(
                new OutboxSession(context),
                (fact, _, _) => fact is TrainingSessionCanceledIntegrationEvent canceled && canceled.TrainingId == training
                    ? throw new TaskCanceledException("the dependency did not answer in time")
                    : Task.FromResult(new DispatchOutcome([], [])),
                TimeProvider.System,
                Options.Create(new OutboxOptions()),
                NullLogger<OutboxProcessor>.Instance)
            .ProcessBatchAsync("scheduling-outbox-test", CancellationToken.None);

        var message = await MessageOfAsync(context, training);
        message.Attempts.Should().Be(1);
        message.Error.Should().Contain("did not answer in time");
        message.NextAttemptOnUtc.Should().NotBeNull();
    }

    /// <summary>
    /// A host that stops during a delivery, spends no attempt: the message waits for its lease.
    /// </summary>
    [Fact]
    public async Task AHostThatStopsDuringADelivery_SpendsNoAttempt_AndLeavesTheLease()
    {
        var interrupted = await GivenAFactAboutAsync(await GivenASessionAsync());
        var consumer = new RunsUntilTheHostStops();

        await DeliverUntilAsync(
            services => services.AddSingleton<IIntegrationEventHandler<TrainingSessionCanceledIntegrationEvent>>(consumer),
            _ => Task.FromResult(consumer.HasReceived(interrupted)));

        consumer.HasReceived(interrupted).Should().BeTrue("the host has to stop while the delivery is under way");
        await using var scope = database.OpenScope();
        var message = await MessageOfAsync(scope.ServiceProvider.GetRequiredService<SchedulingDbContext>(), interrupted);
        message.Attempts.Should().Be(0, "a shutdown is not a failure of the consumer");
        message.Error.Should().BeNull();
        message.ProcessedOnUtc.Should().BeNull();
        message.ClaimedUntil.Should().NotBeNull("the lease is what returns the message to the pool");
    }

    private async Task<TrainingSessionId> GivenASessionAsync()
    {
        await using var scope = database.OpenScope();
        var (session, _) = Sessions.ReadyDraft();
        scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().Add(session);
        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

        return session.Id;
    }

    // Answers the training the fact names, which is what tells two facts about one session apart.
    private async Task<Guid> GivenAFactAboutAsync(TrainingSessionId session)
    {
        var training = Guid.CreateVersion7();
        await using var scope = database.OpenScope();
        await scope.ServiceProvider.GetRequiredService<IIntegrationEventPublisher<ISchedulingUnitOfWork>>()
            .PublishAsync(new TrainingSessionCanceledIntegrationEvent(
                session.Value, training, Guid.CreateVersion7(), "BelowMinimum", true, DateTimeOffset.UtcNow));
        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

        return training;
    }

    private static Task<OutboxMessage> MessageOfAsync(SchedulingDbContext context, Guid training) =>
        context.Set<OutboxMessage>().AsNoTracking()
            .SingleAsync(message => message.Payload.Contains(training.ToString()));

    // Runs the worker of production with two consumers of the test's own, one of which loses a race.
    private Task DeliverUntilAsync(Func<SchedulingDbContext, Task<bool>> settled) =>
        DeliverUntilAsync(
            services => services
                .AddSingleton(new Rival(database))
                .AddScoped<IIntegrationEventHandler<TrainingSessionCanceledIntegrationEvent>, AlwaysDelivers>()
                .AddScoped<IIntegrationEventHandler<TrainingSessionCanceledIntegrationEvent>, ChangesTheMinimum>(),
            settled);

    // Runs the worker of production with the consumers a test registers: the module's write to
    // people, through ports this suite does not register. The wait ends well within the lease, so a
    // message left claimed shows as one nobody recorded.
    private async Task DeliverUntilAsync(
        Action<IServiceCollection> registerConsumers,
        Func<SchedulingDbContext, Task<bool>> settled)
    {
        using var host = database.Compose(services =>
        {
            foreach (var consumer in services.Where(IsAConsumer).ToList())
            {
                services.Remove(consumer);
            }

            registerConsumers(services);
        });
        using var worker = ActivatorUtilities.CreateInstance<OutboxDeliveryWorker<SchedulingDbContext>>(host.Services);
        await worker.StartAsync(CancellationToken.None);

        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        var isSettled = false;
        while (!isSettled && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100));
            await using var scope = database.OpenScope();
            isSettled = await settled(scope.ServiceProvider.GetRequiredService<SchedulingDbContext>());
        }

        await worker.StopAsync(CancellationToken.None);
    }

    private static bool IsAConsumer(ServiceDescriptor service) =>
        service.ServiceType.IsGenericType
        && service.ServiceType.GetGenericTypeDefinition() == typeof(IIntegrationEventHandler<>);

    private static async Task ChangeMinimumAsync(IServiceProvider scoped, TrainingSessionId id, int minimum, CancellationToken cancellationToken)
    {
        var sessions = scoped.GetRequiredService<ITrainingSessionRepository>();
        var session = (await sessions.GetByIdAsync(id, cancellationToken))!;
        session.ChangeMinimumParticipants(MinimumParticipants.Create(minimum).ShouldBeSuccess()).ShouldBeSuccess();
        sessions.Update(session);
        await scoped.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync(cancellationToken);
    }

    /// <summary>A consumer that has nothing to do, and so always delivers.</summary>
    private sealed class AlwaysDelivers : IIntegrationEventHandler<TrainingSessionCanceledIntegrationEvent>
    {
        public string ConsumerName => "Test.AlwaysDelivers";

        public Task HandleAsync(TrainingSessionCanceledIntegrationEvent integrationEvent, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    /// <summary>A consumer whose dependency never answers for one fact, on a token of its own.</summary>
    private sealed class TimesOut(Guid training) : IIntegrationEventHandler<TrainingSessionCanceledIntegrationEvent>
    {
        public string ConsumerName => "Test.TimesOut";

        public async Task HandleAsync(TrainingSessionCanceledIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            if (integrationEvent.TrainingId == training)
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                deadline.CancelAfter(TimeSpan.FromMilliseconds(20));
                await Task.Delay(Timeout.InfiniteTimeSpan, deadline.Token);
            }
        }
    }

    /// <summary>A consumer that is still at work when the host stops.</summary>
    private sealed class RunsUntilTheHostStops : IIntegrationEventHandler<TrainingSessionCanceledIntegrationEvent>
    {
        private readonly ConcurrentDictionary<Guid, bool> _received = new();

        public string ConsumerName => "Test.RunsUntilTheHostStops";

        public bool HasReceived(Guid training) => _received.ContainsKey(training);

        public Task HandleAsync(TrainingSessionCanceledIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            _received.TryAdd(integrationEvent.TrainingId, true);

            return Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }
    }

    /// <summary>
    /// A consumer that changes the session its fact names, and loses the first time to a rival who
    /// commits between its read and its save.
    /// </summary>
    private sealed class ChangesTheMinimum(IServiceProvider scoped, Rival rival)
        : IIntegrationEventHandler<TrainingSessionCanceledIntegrationEvent>
    {
        public static MinimumParticipants Minimum { get; } = MinimumParticipants.Create(4).ShouldBeSuccess();

        public string ConsumerName => "Test.ChangesTheMinimum";

        public async Task HandleAsync(TrainingSessionCanceledIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            var id = TrainingSessionId.Create(integrationEvent.TrainingSessionId);

            // The repository answers the instance this session already tracks, so the rival's
            // commit leaves the change below holding a version nobody has anymore.
            await scoped.GetRequiredService<ITrainingSessionRepository>().GetByIdAsync(id, cancellationToken);
            await rival.CommitOnceAsync(id, cancellationToken);
            await ChangeMinimumAsync(scoped, id, Minimum.Count, cancellationToken);
        }
    }

    /// <summary>Another writer of the same session, who commits once.</summary>
    private sealed class Rival(SchedulingDatabase database)
    {
        private bool _hasCommitted;

        public static MinimumParticipants Minimum { get; } = MinimumParticipants.Create(3).ShouldBeSuccess();

        public async Task CommitOnceAsync(TrainingSessionId id, CancellationToken cancellationToken)
        {
            if (_hasCommitted)
            {
                return;
            }

            _hasCommitted = true;
            await using var scope = database.OpenScope();
            await ChangeMinimumAsync(scope.ServiceProvider, id, Minimum.Count, cancellationToken);
        }
    }
}
