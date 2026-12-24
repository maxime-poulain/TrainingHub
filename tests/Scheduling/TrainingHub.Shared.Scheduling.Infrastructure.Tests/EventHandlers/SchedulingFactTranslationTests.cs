using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.EventHandlers;

/// <summary>
/// How Scheduling's domain events become the facts it publishes, through the publisher of its
/// own unit of work (ADR 0132).
/// </summary>
public sealed class SchedulingFactTranslationTests
{
    private readonly Mock<IIntegrationEventPublisher<ISchedulingUnitOfWork>> _publisher = new();
    private IntegrationEvent? _published;

    /// <summary>Records what the handler under test stages.</summary>
    public SchedulingFactTranslationTests() =>
        _publisher
            .Setup(publisher => publisher.PublishAsync(It.IsAny<IntegrationEvent>(), It.IsAny<CancellationToken>()))
            .Callback<IntegrationEvent, CancellationToken>((fact, _) => _published = fact)
            .Returns(Task.CompletedTask);

    /// <summary>A missed start stages one logistical notice, separate from the private answer.</summary>
    [Theory]
    [InlineData("Pending", false)]
    [InlineData("Accepted", false)]
    [InlineData("Declined", false)]
    [InlineData("Expired", false)]
    [InlineData("Unavailable", false)]
    [InlineData("Postponed", true)]
    [InlineData("Withdrawn", false)]
    [InlineData("TakenBack", false)]
    [InlineData("ReturnRequested", false)]
    [InlineData("ReturnAccepted", false)]
    [InlineData("ReturnDeclined", false)]
    [InlineData("ReturnExpired", false)]
    [InlineData("ReturnUnavailable", false)]
    [InlineData("ReturnWithdrawn", false)]
    [InlineData("GivenUp", false)]
    public async Task Replacement_StagesOneParticipantNoticeOnlyForAMissedStart(string outcome, bool postponed)
    {
        var occurrence = TrainingOccurrenceId.Generate();
        var change = new TrainerReplacementChangedDomainEvent(
            TrainingSessionId.Generate(), TrainingId.Generate(), null, null, TrainerId.Generate(), null,
            ReplacementOutcome.FromName(outcome), Moments.ScheduleIn(30), occurrence);

        await new PublishIntegrationEventWhenTrainerReplacementChangedDomainEventHandler(_publisher.Object)
            .Handle(change, CancellationToken.None);

        var expected = new TrainingOccurrencePostponedIntegrationEvent(
            change.SessionId.Value, occurrence.Value, change.TrainingId.Value, change.FirstSlot.StartsAt);
        _publisher.Verify(publisher => publisher.PublishAsync(expected, CancellationToken.None),
            postponed ? Times.Once() : Times.Never());
        _publisher.Verify(publisher => publisher.PublishAsync(It.IsAny<TrainerReplacementChangedIntegrationEvent>(),
            CancellationToken.None), Times.Once());
        _publisher.VerifyNoOtherCalls();
    }

    /// <summary>
    /// A class called off is announced with its cause and both trainers it concerns, never its note. It says whether
    /// the assigned one still had to answer a request to give it back (NOT-55).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACanceledClass_IsPublishedWithItsCauseAndItsTrainers(bool askedBack)
    {
        var canceled = new TrainingOccurrenceCanceledDomainEvent(TrainingSessionId.Generate(), TrainingId.Generate(),
            TrainingOccurrenceId.Generate(), TrainerId.Generate(), TrainerId.Generate(), CancellationCause.VenueUnavailable,
            Moments.ScheduleIn(30), askedBack ? TrainerReplacementId.Generate() : null);

        await new PublishIntegrationEventWhenTrainingOccurrenceCanceledDomainEventHandler(_publisher.Object)
            .Handle(canceled, CancellationToken.None);

        _published.Should().Be(new TrainingOccurrenceCanceledIntegrationEvent(canceled.TrainingSessionId.Value,
            canceled.TrainingOccurrenceId.Value, canceled.TrainingId.Value, canceled.TrainerId.Value,
            canceled.AssignedTrainerId.Value, "VenueUnavailable", canceled.Schedule.StartsAt, askedBack));
    }

    /// <summary>NOT-30. A move names when it was confirmed, never the address or the reason.</summary>
    [Fact]
    public async Task AMovedClass_IsPublishedWithoutItsAddress()
    {
        var change = VenueChange.Create(Deliveries.Elsewhere(), Deliveries.Elsewhere(8), Deliveries.BurstPipe(),
            UserId.Generate(), Moments.Now).ShouldBeSuccess();
        var moved = new TrainingOccurrenceVenueChangedDomainEvent(TrainingSessionId.Generate(), TrainingId.Generate(),
            TrainingOccurrenceId.Generate(), TrainerId.Generate(), TrainerId.Generate(), change);

        await new PublishIntegrationEventWhenTrainingOccurrenceVenueChangedDomainEventHandler(_publisher.Object)
            .Handle(moved, CancellationToken.None);

        _published.Should().Be(new TrainingOccurrenceVenueChangedIntegrationEvent(moved.TrainingSessionId.Value,
            moved.TrainingOccurrenceId.Value, moved.TrainingId.Value, moved.TrainerId.Value, moved.AssignedTrainerId.Value, Moments.Now));
    }

    /// <summary>The session identifier alone is enough for the thank-you email.</summary>
    [Fact]
    public async Task Completion_StagesOnlyTheSessionIdentifier()
    {
        var completed = new TrainingSessionCompletedDomainEvent(TrainingSessionId.Generate());

        await new PublishIntegrationEventWhenTrainingSessionCompletedDomainEventHandler(_publisher.Object)
            .Handle(completed, CancellationToken.None);

        _published.Should().Be(new TrainingSessionCompletedIntegrationEvent(completed.TrainingSessionId.Value));
    }

    /// <summary>
    /// A cancellation, is published with its cause, whether the system decided it, and the first day.
    /// </summary>
    [Theory]
    [InlineData("BelowMinimum", true)]
    [InlineData("TrainerUnavailable", false)]
    public async Task ACancellation_IsPublishedWithItsCauseAndWhoDecidedIt(string cause, bool byTheSystem)
    {
        var firstDay = Moments.ScheduleIn(days: 30);
        var canceled = new TrainingSessionCanceledDomainEvent(
            TrainingSessionId.Generate(),
            TrainingId.Generate(),
            TrainerId.Generate(),
            CauseNamed(cause),
            firstDay);

        await new PublishIntegrationEventWhenTrainingSessionCanceledDomainEventHandler(_publisher.Object)
            .Handle(canceled, CancellationToken.None);

        _published.Should().Be(new TrainingSessionCanceledIntegrationEvent(
            canceled.TrainingSessionId.Value,
            canceled.TrainingId.Value,
            canceled.TrainerId.Value,
            cause,
            byTheSystem,
            firstDay.StartsAt));
    }

    /// <summary>
    /// A moved day, is published with both schedules and its reason.
    /// </summary>
    [Fact]
    public async Task AMovedDay_IsPublishedWithBothSchedulesAndItsReason()
    {
        var previous = Moments.ScheduleIn(days: 30);
        var moved = Moments.ScheduleIn(days: 37, hours: 2);
        var rescheduled = new TrainingOccurrenceRescheduledDomainEvent(
            TrainingSessionId.Generate(),
            TrainingId.Generate(),
            TrainingOccurrenceId.Generate(),
            previous,
            moved,
            RescheduleReason.Unforeseen);

        await new PublishIntegrationEventWhenTrainingOccurrenceRescheduledDomainEventHandler(_publisher.Object)
            .Handle(rescheduled, CancellationToken.None);

        _published.Should().Be(new TrainingOccurrenceRescheduledIntegrationEvent(
            rescheduled.TrainingSessionId.Value,
            rescheduled.TrainingId.Value,
            rescheduled.TrainingOccurrenceId.Value,
            previous.StartsAt,
            previous.EndsAt,
            moved.StartsAt,
            moved.EndsAt,
            "Unforeseen"));
    }

    private static CancellationCause CauseNamed(string name) =>
        name == CancellationCause.BelowMinimum.Name
            ? CancellationCause.BelowMinimum
            : CancellationCause.ChosenByTheTrainer(name).ShouldBeSuccess();
}
