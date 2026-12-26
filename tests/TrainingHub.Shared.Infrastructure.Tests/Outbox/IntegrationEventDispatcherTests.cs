using AwesomeAssertions;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Infrastructure.Outbox;
using Moq;
using Xunit;

namespace TrainingHub.Shared.Infrastructure.Tests.Outbox;

/// <summary>
/// The dispatcher, held to its routing table and to its isolation contract.
/// </summary>
/// <remarks>
/// The dispatcher's switch restates the registry's closed set where the routing happens. The
/// compiler now holds the switch to every subtype of the closed <c>IntegrationEvent</c> (ADR 0102),
/// so an event with no route no longer compiles, let alone reaches this suite; the first fact keeps
/// the registry and the instances below from drifting, so that every registered event is seen to
/// route without refusal. The later facts hold ADR 0034's isolation: a consumer's failure is its own outcome, never its
/// neighbor's, and a delivery the ledger already recorded is never run again.
/// </remarks>
public sealed class IntegrationEventDispatcherTests
{
    private static readonly IReadOnlySet<string> NothingDeliveredYet = new HashSet<string>();

    // One hand-built instance per registered event, like the serializer's own guard.
    private static readonly IntegrationEvent[] Instances =
    [
        new TrainerCreatedIntegrationEvent(Guid.NewGuid(), "John", "Doe", "john.doe@example.com", "en"),
        new TrainerContactEmailChangedIntegrationEvent(Guid.NewGuid(), "old@example.com", "new@example.com", "en"),
        new TrainerSuspendedIntegrationEvent(Guid.NewGuid(), "Repeated breaches of the content policy."),
        new TrainerReinstatedIntegrationEvent(Guid.NewGuid()),
        new TrainerContactedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), "Ada", "Lovelace", "ada@example.com", "Is this course running in June?"),
        new TrainingCreatedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new TrainingEditedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new TrainingTransferredIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
        new TrainingPublishedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new TrainingUnpublishedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new TrainingWithheldIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), "A withheld training", "Misleading claims."),
        new TrainingDeletedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new TrainerDeletedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new PasswordResetRequestedIntegrationEvent("grace.hopper@example.org"),
        new EmailVerificationRequestedIntegrationEvent(Guid.NewGuid()),
        new PasswordChangedIntegrationEvent(Guid.NewGuid(), "grace.hopper@example.org", "grace.hopper", "en"),
        new AccountErasedIntegrationEvent(Guid.NewGuid(), "grace.hopper@example.org", "grace.hopper", "en"),
        new TrainingSessionMaintainedIntegrationEvent(Guid.NewGuid()),
        new TrainingSessionCompletedIntegrationEvent(Guid.NewGuid()),
        new TrainingSessionCanceledIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "BelowMinimum", true, DateTimeOffset.UnixEpoch),
        new TrainingOccurrenceVenueChangedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch),
        new TrainingOccurrenceCanceledIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "VenueUnavailable", DateTimeOffset.UnixEpoch),
        new TrainingOccurrencePostponedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch),
        new TrainingOccurrenceRescheduledIntegrationEvent(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddHours(3),
            DateTimeOffset.UnixEpoch.AddDays(1),
            DateTimeOffset.UnixEpoch.AddDays(1).AddHours(3),
            "Planned"),
        new ParticipantEnrolledIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Onsite", 3, 12, DateTimeOffset.UnixEpoch),
        new SeatOfferedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
        new TrainerReplacementChangedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Accepted", DateTimeOffset.UnixEpoch),
        new EnrollmentRefusedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
        new ParticipantDeclinedOccurrenceIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddHours(3)),
        new ParticipationBreakRequestedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 2,
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(14)),
        new ParticipationBreakDecidedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), true, 2,
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(14)),
        new MakeUpChangedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Proposed",
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(14), DateTimeOffset.UnixEpoch.AddDays(1), DateTimeOffset.UnixEpoch.AddDays(90)),
        new ParticipantReturnedFromBreakIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, DateTimeOffset.UnixEpoch),
        new RoomClosureAffectedSessionIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
        new NewDateReminderDueIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1)),
        new NewDateEscalationDueIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1)),
        new ParticipantLeftIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch),
        new ParticipantWithdrewIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Remote", 0, 20, DateTimeOffset.UnixEpoch),
        new TrainingSessionRemoteAccessChangedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new EnrollmentReconfirmationDueIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new FeedbackReminderDueIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()),
        new AnswerRemovedIntegrationEvent(Guid.NewGuid()),
        new TrainingOccurrenceReminderDueIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch),
        new ParticipantChangedSeatIntegrationEvent(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Remote",
            "Onsite",
            7,
            12,
            DateTimeOffset.UnixEpoch.AddDays(3),
            DateTimeOffset.UnixEpoch.AddDays(3).AddHours(8),
            DateTimeOffset.UnixEpoch),
    ];

    private static IntegrationEventDispatcher CreateSut(
        params IIntegrationEventHandler<TrainerCreatedIntegrationEvent>[] consumers) =>
        new(consumers, [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], []);

    private static Mock<IIntegrationEventHandler<TrainerCreatedIntegrationEvent>> CreateConsumer(string name)
    {
        var consumer = new Mock<IIntegrationEventHandler<TrainerCreatedIntegrationEvent>>();
        consumer.SetupGet(handler => handler.ConsumerName).Returns(name);
        return consumer;
    }

    /// <summary>
    /// Every registered event, has a route.
    /// </summary>
    /// <remarks>
    /// Dispatched with no consumer attached: no consumer answering is a legitimate runtime state
    /// (the architecture rule is what demands consumers exist), but no *route* existing would be
    /// the switch lagging behind the registry, and that must fail here before it fails in the
    /// worker.
    /// </remarks>
    [Fact]
    public async Task EveryRegisteredEvent_HasARoute()
    {
        var sut = CreateSut();

        foreach (var instance in Instances)
        {
            var act = () => sut.DispatchAsync(instance, NothingDeliveredYet, CancellationToken.None);
            await act.Should().NotThrowAsync($"{instance.GetType().Name} is registered, so the switch must route it");
        }

        Instances.Select(instance => instance.GetType())
            .Should().BeEquivalentTo(IntegrationEventTypes.All,
                "every event the registry names must appear once in this test's instances");
    }

    /// <summary>
    /// Dispatch, reaches every registered consumer, with the fact intact.
    /// </summary>
    [Fact]
    public async Task Dispatch_ReachesEveryRegisteredConsumer_WithTheFactIntact()
    {
        var first = CreateConsumer("First");
        var second = CreateConsumer("Second");
        var sut = CreateSut(first.Object, second.Object);

        var fact = new TrainerCreatedIntegrationEvent(Guid.NewGuid(), "Ada", "Lovelace", "ada@example.com", "en");
        var outcome = await sut.DispatchAsync(fact, NothingDeliveredYet, CancellationToken.None);

        first.Verify(h => h.HandleAsync(fact, It.IsAny<CancellationToken>()), Times.Once);
        second.Verify(h => h.HandleAsync(fact, It.IsAny<CancellationToken>()), Times.Once);
        outcome.Delivered.Should().Equal("First", "Second");
        outcome.EveryConsumerSettled.Should().BeTrue();
    }

    /// <summary>
    /// A throwing consumer, does not stop its neighbor.
    /// </summary>
    [Fact]
    public async Task AThrowingConsumer_DoesNotStopItsNeighbor()
    {
        var first = CreateConsumer("First");
        var thrown = new InvalidOperationException("the reaction failed");
        first.Setup(h => h.HandleAsync(It.IsAny<TrainerCreatedIntegrationEvent>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(thrown);
        var second = CreateConsumer("Second");
        var sut = CreateSut(first.Object, second.Object);

        var fact = new TrainerCreatedIntegrationEvent(Guid.NewGuid(), "Ada", "Lovelace", "ada@example.com", "en");
        var outcome = await sut.DispatchAsync(fact, NothingDeliveredYet, CancellationToken.None);

        second.Verify(h => h.HandleAsync(fact, It.IsAny<CancellationToken>()), Times.Once,
            "a neighbor's failure is the neighbor's outcome, not this consumer's");
        outcome.Delivered.Should().Equal("Second");
        outcome.Failures.Should().ContainSingle()
            .Which.Should().Be(new ConsumerFailure("First", thrown));
        outcome.EveryConsumerSettled.Should().BeFalse();
    }

    /// <summary>
    /// A consumer that times out, is a failed delivery, and its neighbor still runs.
    /// </summary>
    /// <remarks>
    /// A client that gives up on its own deadline throws the same exception a stopping host does.
    /// Only the token of the pass tells the two apart.
    /// </remarks>
    [Fact]
    public async Task AConsumerThatTimesOut_IsAFailedDelivery_AndItsNeighborStillRuns()
    {
        var first = CreateConsumer("First");
        var timeout = new TaskCanceledException("the dependency did not answer in time");
        first.Setup(h => h.HandleAsync(It.IsAny<TrainerCreatedIntegrationEvent>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(timeout);
        var second = CreateConsumer("Second");
        var sut = CreateSut(first.Object, second.Object);

        var fact = new TrainerCreatedIntegrationEvent(Guid.NewGuid(), "Ada", "Lovelace", "ada@example.com", "en");
        var outcome = await sut.DispatchAsync(fact, NothingDeliveredYet, CancellationToken.None);

        outcome.Failures.Should().ContainSingle()
            .Which.Should().Be(new ConsumerFailure("First", timeout));
        outcome.Delivered.Should().Equal("Second");
    }

    /// <summary>
    /// A stopping host, aborts the pass, without an outcome.
    /// </summary>
    [Fact]
    public async Task AStoppingHost_AbortsThePass_WithoutAnOutcome()
    {
        using var stopping = new CancellationTokenSource();
        var first = CreateConsumer("First");
        first.Setup(h => h.HandleAsync(It.IsAny<TrainerCreatedIntegrationEvent>(), It.IsAny<CancellationToken>()))
            .Returns((TrainerCreatedIntegrationEvent _, CancellationToken cancellationToken) =>
            {
                stopping.Cancel();
                return Task.FromCanceled(cancellationToken);
            });
        var second = CreateConsumer("Second");
        var sut = CreateSut(first.Object, second.Object);

        var fact = new TrainerCreatedIntegrationEvent(Guid.NewGuid(), "Ada", "Lovelace", "ada@example.com", "en");
        var act = () => sut.DispatchAsync(fact, NothingDeliveredYet, stopping.Token);

        await act.Should().ThrowAsync<OperationCanceledException>(
            "a pass the host interrupted is delivered again, and costs the message no attempt");
        second.Verify(h => h.HandleAsync(It.IsAny<TrainerCreatedIntegrationEvent>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// An already delivered consumer, is not run again.
    /// </summary>
    [Fact]
    public async Task AnAlreadyDeliveredConsumer_IsNotRunAgain()
    {
        var first = CreateConsumer("First");
        var second = CreateConsumer("Second");
        var sut = CreateSut(first.Object, second.Object);

        var fact = new TrainerCreatedIntegrationEvent(Guid.NewGuid(), "Ada", "Lovelace", "ada@example.com", "en");
        var outcome = await sut.DispatchAsync(fact, new HashSet<string> { "First" }, CancellationToken.None);

        first.Verify(h => h.HandleAsync(It.IsAny<TrainerCreatedIntegrationEvent>(), It.IsAny<CancellationToken>()),
            Times.Never, "what the ledger already records must not be delivered twice");
        second.Verify(h => h.HandleAsync(fact, It.IsAny<CancellationToken>()), Times.Once);
        outcome.Delivered.Should().Equal(["Second"],
            "the skipped consumer ran in an earlier pass, and reporting it again would write a duplicate ledger row");
        outcome.EveryConsumerSettled.Should().BeTrue();
    }
}
