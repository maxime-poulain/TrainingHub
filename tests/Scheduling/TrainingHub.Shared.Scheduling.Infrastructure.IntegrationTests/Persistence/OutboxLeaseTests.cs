using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Infrastructure.Outbox;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// Exercises the shared outbox processor against SQL Server with independent sessions for competing
/// claimants. The clock and dispatch gates control the interleaving without sleeping (ADR 0025, ADR 0034).
/// </summary>
public sealed class OutboxLeaseTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private const string FirstClaimant = "first-worker";
    private const string RivalClaimant = "rival-worker";
    private const string ConsumerName = "Test.LeaseConsumer";

    private static readonly DateTimeOffset ClaimTime = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Two workers can deliver different messages while the first one's unexpired claim is still held.
    /// </summary>
    [Fact]
    public async Task CompetingWorkers_ClaimDifferentMessages_AndDoNotReplayAnUnexpiredClaim()
    {
        var ids = await GivenMessagesAsync(2);
        var gate = new DeliveryGate();
        var firstWorker = ProcessAsync(FirstClaimant, ClaimTime, 1, gate.DispatchAsync);

        try
        {
            (await gate.Entered.WaitAsync(WaitLimit)).Should().Be(ids[0]);
            var rivalReceived = new List<Guid>();

            var rivalCount = await ProcessAsync(RivalClaimant, ClaimTime.AddSeconds(1), 1, (fact, _, _) =>
            {
                rivalReceived.Add(MessageIdOf(fact));

                return Task.FromResult(Delivered());
            });

            rivalCount.Should().Be(1);
            rivalReceived.Should().Equal(ids[1]);

            var unexpired = await MessageAsync(ids[0]);
            unexpired.ClaimedBy.Should().Be(FirstClaimant);
            unexpired.ClaimedUntil.Should().Be((ClaimTime + LeaseDuration).UtcDateTime);
            unexpired.ProcessedOnUtc.Should().BeNull();

            (await ProcessAsync(RivalClaimant, ClaimTime.AddSeconds(1), 1, UnexpectedDispatch))
                .Should().Be(0, "the only unsettled message still belongs to the first worker");
        }
        finally
        {
            gate.Complete(Delivered());
            await firstWorker;
        }

        (await firstWorker).Should().Be(1);
        await ShouldBeDeliveredAsync(ids[0], FirstClaimant);
        await ShouldBeDeliveredAsync(ids[1], RivalClaimant);
    }

    /// <summary>
    /// When a worker stops in flight, its message remains unavailable until its lease expires,
    /// then another worker can settle it without spending a failed attempt.
    /// </summary>
    [Fact]
    public async Task AnExpiredLease_AllowsAnotherWorkerToResumeDelivery()
    {
        var ids = await GivenMessagesAsync(1);
        var gate = new DeliveryGate();
        using var shutdown = new CancellationTokenSource();
        var firstWorker = ProcessAsync(FirstClaimant, ClaimTime, 1, gate.DispatchAsync, shutdown.Token);

        Exception? interrupted;
        try
        {
            (await gate.Entered.WaitAsync(WaitLimit)).Should().Be(ids[0]);
        }
        finally
        {
            await shutdown.CancelAsync();
            interrupted = await Record.ExceptionAsync(() => firstWorker);
        }

        interrupted.Should().BeAssignableTo<OperationCanceledException>();

        var waiting = await MessageAsync(ids[0]);
        waiting.ProcessedOnUtc.Should().BeNull();
        waiting.Attempts.Should().Be(0);
        waiting.Error.Should().BeNull();
        waiting.ClaimedUntil.Should().Be((ClaimTime + LeaseDuration).UtcDateTime);

        (await ProcessAsync(RivalClaimant, ClaimTime + LeaseDuration - TimeSpan.FromSeconds(1), 1, UnexpectedDispatch))
            .Should().Be(0, "the lease is still valid one second before expiry");

        var received = new List<Guid>();
        (await ProcessAsync(RivalClaimant, ClaimTime + LeaseDuration + TimeSpan.FromSeconds(1), 1, (fact, _, _) =>
        {
            received.Add(MessageIdOf(fact));

            return Task.FromResult(Delivered());
        })).Should().Be(1);

        received.Should().Equal(ids[0]);
        await ShouldBeDeliveredAsync(ids[0], RivalClaimant);
    }

    /// <summary>
    /// An expired claimant may have already entered a consumer, but it may no longer record
    /// either a delivery or a failure once a rival has claimed the envelope.
    /// </summary>
    /// <param name="succeeds">Whether the original dispatch returns success or failure.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AStaleWorker_CannotOverwriteANewerWorkersClaim(bool succeeds)
    {
        var ids = await GivenMessagesAsync(1);
        var firstGate = new DeliveryGate();
        var rivalGate = new DeliveryGate();
        var takeover = ClaimTime + LeaseDuration + TimeSpan.FromSeconds(1);
        var firstWorker = ProcessAsync(FirstClaimant, ClaimTime, 1, firstGate.DispatchAsync);

        try
        {
            (await firstGate.Entered.WaitAsync(WaitLimit)).Should().Be(ids[0]);
            var rivalWorker = ProcessAsync(RivalClaimant, takeover, 1, rivalGate.DispatchAsync);

            try
            {
                (await rivalGate.Entered.WaitAsync(WaitLimit)).Should().Be(ids[0]);
                var oldOutcome = succeeds ? Delivered() : Failed();
                firstGate.Complete(oldOutcome);

                // A conditional save may reject the stale writer with a concurrency conflict.
                // The durable state during the rival's delivery is what must remain intact.
                var exception = await Record.ExceptionAsync(() => firstWorker);
                exception?.Should().BeAssignableTo<DbUpdateConcurrencyException>();

                var owned = await MessageAsync(ids[0]);
                owned.ClaimedBy.Should().Be(RivalClaimant);
                owned.ClaimedUntil.Should().Be((takeover + LeaseDuration).UtcDateTime,
                    "an expired worker cannot release someone else's lease");
                owned.ProcessedOnUtc.Should().BeNull();
                owned.Attempts.Should().Be(0);
                owned.Error.Should().BeNull();
                owned.NextAttemptOnUtc.Should().BeNull();
                (await DeliveredConsumersAsync(ids[0])).Should().BeEmpty(
                    "an expired worker cannot settle a consumer under the rival's lease");
            }
            finally
            {
                rivalGate.Complete(Delivered());
                // Both workers can reach the same consumer under at-least-once delivery. If the
                // stale writer already put a ledger entry in the database, record the rival's
                // exception without masking the assertion that diagnosed that earlier write.
                await Record.ExceptionAsync(() => rivalWorker);
            }

            (await rivalWorker).Should().Be(1);
        }
        finally
        {
            firstGate.Complete(Delivered());
            await Record.ExceptionAsync(() => firstWorker);
        }

        await ShouldBeDeliveredAsync(ids[0], RivalClaimant);
    }

    /// <summary>
    /// A slow first delivery outlives the batch lease. A rival settles the second message before
    /// the first worker ever enters that message's consumer.
    /// </summary>
    [Fact]
    public async Task AnExpiredBatch_DoesNotReplayAMessageAnotherWorkerAlreadyDelivered()
    {
        var ids = await GivenMessagesAsync(2);
        var gate = new DeliveryGate();
        var firstWorkerReceived = new List<Guid>();
        var firstWorker = ProcessAsync(FirstClaimant, ClaimTime, 2, (fact, delivered, token) =>
        {
            var id = MessageIdOf(fact);
            firstWorkerReceived.Add(id);

            return id == ids[0] ? gate.DispatchAsync(fact, delivered, token) : Task.FromResult(Delivered());
        });

        Exception? exception;
        try
        {
            (await gate.Entered.WaitAsync(WaitLimit)).Should().Be(ids[0]);
            var rivalReceived = new List<Guid>();

            // The first message fails for this worker. That leaves no ledger entry for it that
            // could stop the original worker before it reaches the second, already settled message.
            (await ProcessAsync(RivalClaimant, ClaimTime + LeaseDuration + TimeSpan.FromSeconds(1), 2, (fact, _, _) =>
            {
                var id = MessageIdOf(fact);
                rivalReceived.Add(id);

                return Task.FromResult(id == ids[0] ? Failed() : Delivered());
            })).Should().Be(2);

            rivalReceived.Should().Equal(ids);
            await ShouldBeDeliveredAsync(ids[1], RivalClaimant);
        }
        finally
        {
            gate.Complete(Delivered());
            // A duplicate ledger insert may fail the save on the existing implementation. Check
            // the consumer entry itself below, which no SQL constraint can undo.
            exception = await Record.ExceptionAsync(() => firstWorker);
        }

        firstWorkerReceived.Should().ContainSingle(
            "the second message was already delivered before this worker reached its consumer").Which.Should().Be(ids[0]);
        exception.Should().BeNull("a worker losing a lease must leave the settled message alone");
        await ShouldBeDeliveredAsync(ids[1], RivalClaimant);
    }

    /// <summary>
    /// A delivery that lasts longer than the lease keeps it: the worker renews the claim while
    /// its consumers run, so no rival takes the message and delivers it a second time.
    /// </summary>
    [Fact]
    public async Task ADeliveryLongerThanTheLease_KeepsItsClaim()
    {
        var ids = await GivenMessagesAsync(1);
        var gate = new DeliveryGate();
        var clock = new ManualClock(ClaimTime);
        var firstWorker = ProcessAsync(FirstClaimant, clock, 1, gate.DispatchAsync);

        try
        {
            (await gate.Entered.WaitAsync(WaitLimit)).Should().Be(ids[0]);

            var renewedAt = ClaimTime + LeaseDuration - TimeSpan.FromSeconds(10);
            clock.MoveTo(renewedAt);

            await ShouldBeClaimedUntilAsync(ids[0], renewedAt + LeaseDuration);
            (await ProcessAsync(RivalClaimant, ClaimTime + LeaseDuration + TimeSpan.FromSeconds(1), 1, UnexpectedDispatch))
                .Should().Be(0, "the first worker is still delivering the message");
        }
        finally
        {
            gate.Complete(Delivered());
            await firstWorker;
        }

        await ShouldBeDeliveredAsync(ids[0], FirstClaimant);
    }

    /// <summary>
    /// An expired claimant that finishes after the rival settled the message leaves the envelope
    /// and the ledger as the rival wrote them.
    /// </summary>
    /// <param name="succeeds">Whether the original dispatch returns success or failure.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AStaleWorker_FinishingAfterTheRivalDelivered_LeavesTheMessageAlone(bool succeeds)
    {
        var ids = await GivenMessagesAsync(1);
        var gate = new DeliveryGate();
        var firstWorker = ProcessAsync(FirstClaimant, ClaimTime, 1, gate.DispatchAsync);

        try
        {
            (await gate.Entered.WaitAsync(WaitLimit)).Should().Be(ids[0]);
            (await ProcessAsync(RivalClaimant, ClaimTime + LeaseDuration + TimeSpan.FromSeconds(1), 1,
                (_, _, _) => Task.FromResult(Delivered()))).Should().Be(1);
        }
        finally
        {
            gate.Complete(succeeds ? Delivered() : Failed());
        }

        (await firstWorker).Should().Be(1);
        await ShouldBeDeliveredAsync(ids[0], RivalClaimant);
    }

    private async Task ShouldBeClaimedUntilAsync(Guid id, DateTimeOffset expected)
    {
        using var deadline = new CancellationTokenSource(WaitLimit);

        while ((await MessageAsync(id)).ClaimedUntil != expected.UtcDateTime)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), deadline.Token);
        }
    }

    private async Task<Guid[]> GivenMessagesAsync(int count)
    {
        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        // Each test in this class shares its isolated fixture database, including the outbox ledger.
        // Delete the envelopes (the ledger cascades) so claim counts do not depend on test order.
        await context.Set<OutboxMessage>().ExecuteDeleteAsync();

        var ids = new Guid[count];
        for (var index = 0; index < count; index++)
        {
            var id = Guid.CreateVersion7();
            ids[index] = id;
            var occurredAt = ClaimTime.AddSeconds(index - count);
            var fact = new TrainingSessionCanceledIntegrationEvent(
                Guid.CreateVersion7(), id, Guid.CreateVersion7(), "BelowMinimum", true, occurredAt);
            var (name, version) = IntegrationEventTypes.NameOf(fact.GetType());
            context.Set<OutboxMessage>().Add(new OutboxMessage(
                id, name, version, IntegrationEventSerializer.Serialize(fact), occurredAt.UtcDateTime));
        }

        await context.SaveChangesAsync();

        return ids;
    }

    private Task<int> ProcessAsync(
        string claimant, DateTimeOffset now, int batchSize, FactDispatch dispatch, CancellationToken cancellationToken = default) =>
        ProcessAsync(claimant, new FixedClock(now), batchSize, dispatch, cancellationToken);

    private async Task<int> ProcessAsync(
        string claimant, TimeProvider clock, int batchSize, FactDispatch dispatch, CancellationToken cancellationToken = default)
    {
        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var processor = new OutboxProcessor(
            new OutboxSession(context),
            dispatch,
            clock,
            Options.Create(new OutboxOptions { BatchSize = batchSize, LeaseDuration = LeaseDuration }),
            NullLogger<OutboxProcessor>.Instance);

        return await processor.ProcessBatchAsync(claimant, cancellationToken);
    }

    private async Task<OutboxMessage> MessageAsync(Guid id)
    {
        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();

        return await context.Set<OutboxMessage>().AsNoTracking().SingleAsync(message => message.Id == id);
    }

    private async Task<List<string>> DeliveredConsumersAsync(Guid id)
    {
        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();

        return await context.Set<OutboxMessageConsumer>().AsNoTracking()
            .Where(consumer => consumer.MessageId == id)
            .Select(consumer => consumer.ConsumerName)
            .ToListAsync();
    }

    private async Task ShouldBeDeliveredAsync(Guid id, string claimant)
    {
        var message = await MessageAsync(id);
        message.ClaimedBy.Should().Be(claimant);
        message.ClaimedUntil.Should().BeNull();
        message.ProcessedOnUtc.Should().NotBeNull();
        message.Attempts.Should().Be(0);
        message.Error.Should().BeNull();
        message.NextAttemptOnUtc.Should().BeNull();
        (await DeliveredConsumersAsync(id)).Should().Equal(ConsumerName);
    }

    private static Guid MessageIdOf(IntegrationEvent fact) => ((TrainingSessionCanceledIntegrationEvent)fact).TrainingId;

    private static DispatchOutcome Delivered() => new([ConsumerName], []);

    private static DispatchOutcome Failed() => new([], [new ConsumerFailure(ConsumerName, new InvalidOperationException("Test failure"))]);

    private static readonly FactDispatch UnexpectedDispatch = (_, _, _) =>
        throw new InvalidOperationException("No message should have been claimed.");

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // A clock whose timers fire when the test moves it, so that a renewal happens at a chosen
    // instant rather than after a real wait.
    private sealed class ManualClock(DateTimeOffset start) : TimeProvider
    {
        private readonly Lock _gate = new();
        private readonly List<ManualTimer> _timers = [];
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow()
        {
            lock (_gate)
            {
                return _now;
            }
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(callback, state);

            lock (_gate)
            {
                _timers.Add(timer);
            }

            return timer;
        }

        public void MoveTo(DateTimeOffset now)
        {
            ManualTimer[] timers;

            lock (_gate)
            {
                _now = now;
                timers = [.. _timers];
            }

            foreach (var timer in timers)
            {
                timer.Fire();
            }
        }

        private sealed class ManualTimer(TimerCallback callback, object? state) : ITimer
        {
            private volatile bool _disposed;

            public void Fire()
            {
                if (!_disposed)
                {
                    callback(state);
                }
            }

            public bool Change(TimeSpan dueTime, TimeSpan period) => !_disposed;

            public void Dispose() => _disposed = true;

            public ValueTask DisposeAsync()
            {
                Dispose();

                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class DeliveryGate
    {
        private readonly TaskCompletionSource<Guid> _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<DispatchOutcome> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<Guid> Entered => _entered.Task;

        public Task<DispatchOutcome> DispatchAsync(IntegrationEvent fact, IReadOnlySet<string> _, CancellationToken cancellationToken)
        {
            _entered.TrySetResult(MessageIdOf(fact));

            return _completion.Task.WaitAsync(WaitLimit, cancellationToken);
        }

        public void Complete(DispatchOutcome outcome) => _completion.TrySetResult(outcome);
    }
}
