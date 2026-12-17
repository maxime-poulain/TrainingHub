using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.EventHandlers;

/// <summary>
/// How a seat taken or given back becomes the fact Scheduling publishes: the enrollment's event,
/// with the session read as the change left it (ADR 0136).
/// </summary>
public sealed class EnrollmentFactTranslationTests
{
    private readonly Mock<IIntegrationEventPublisher<ISchedulingUnitOfWork>> _publisher = new();
    private readonly Mock<ITrainingSessionRepository> _sessions = new();
    private IntegrationEvent? _published;

    /// <summary>Records what the handler under test stages.</summary>
    public EnrollmentFactTranslationTests() =>
        _publisher
            .Setup(publisher => publisher.PublishAsync(It.IsAny<IntegrationEvent>(), It.IsAny<CancellationToken>()))
            .Callback<IntegrationEvent, CancellationToken>((fact, _) => _published = fact)
            .Returns(Task.CompletedTask);

    /// <summary>
    /// An enrollment, is published with the session's training, trainer, first day and the seats
    /// its kind now has taken.
    /// </summary>
    [Fact]
    public async Task AnEnrollment_IsPublishedWithTheSeatsAsTheChangeLeftThem()
    {
        var (session, _) = Sessions.Published();
        var participant = UserId.Create(Guid.NewGuid());
        var enrollment = PublishedSessions.Enroll(session, participant);
        var enrolled = enrollment.DomainEvents.OfType<ParticipantEnrolledDomainEvent>().Single();
        Serves(session);

        await new PublishIntegrationEventWhenParticipantEnrolledDomainEventHandler(_sessions.Object, _publisher.Object)
            .Handle(enrolled, CancellationToken.None);

        _published.Should().Be(new ParticipantEnrolledIntegrationEvent(
            enrollment.Id.Value,
            session.Id.Value,
            session.TrainingId.Value,
            session.TrainerId.Value,
            participant.Value,
            "Onsite",
            1,
            session.Delivery!.OnsiteCapacity!.Seats,
            session.Occurrences.Single().Schedule.StartsAt));
    }

    /// <summary>
    /// A remote seat, is published with how many follow remotely and no capacity: a remote room has
    /// none.
    /// </summary>
    [Fact]
    public async Task ARemoteSeat_IsPublishedWithNoCapacity()
    {
        var (session, _) = Sessions.Published(Deliveries.Hybrid());
        session.ReserveSeat(DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        var enrolled = new ParticipantEnrolledDomainEvent(
            EnrollmentId.Generate(), session.Id, UserId.Create(Guid.NewGuid()), DeliveryChoice.Remote);
        Serves(session);

        await new PublishIntegrationEventWhenParticipantEnrolledDomainEventHandler(_sessions.Object, _publisher.Object)
            .Handle(enrolled, CancellationToken.None);

        var fact = _published.Should().BeOfType<ParticipantEnrolledIntegrationEvent>().Subject;
        fact.SeatsTaken.Should().Be(1);
        fact.Seats.Should().BeNull();
    }

    /// <summary>
    /// A seat in the room, is published with the seats taken on the room's fullest day: a
    /// participant who enrolled for the room and follows every day remotely is not counted in it
    /// (ADR 0142).
    /// </summary>
    [Fact]
    public async Task ASeatInTheRoom_IsPublishedWithTheSeatsOfTheRoomsFullestDay()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var elsewhere = PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));
        foreach (var day in session.Occurrences.Select(occurrence => occurrence.Id).ToArray())
        {
            EnrollmentDomainService.ChangeSeat(session, elsewhere, day, DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        }

        var enrollment = PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));
        var enrolled = enrollment.DomainEvents.OfType<ParticipantEnrolledDomainEvent>().Single();
        Serves(session);

        await new PublishIntegrationEventWhenParticipantEnrolledDomainEventHandler(_sessions.Object, _publisher.Object)
            .Handle(enrolled, CancellationToken.None);

        session.Occupancy.Onsite.Should().Be(2, "both enrolled for the room");
        _published.Should().BeOfType<ParticipantEnrolledIntegrationEvent>()
            .Which.SeatsTaken.Should().Be(1, "one of them sits in it on any day");
    }

    /// <summary>
    /// A withdrawal, is published with the seats its kind has left taken once the seat went back.
    /// </summary>
    [Fact]
    public async Task AWithdrawal_IsPublishedWithTheSeatsAsTheChangeLeftThem()
    {
        var (session, _) = Sessions.Published();
        var enrollment = PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));
        PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));
        EnrollmentDomainService.Withdraw(session, enrollment, Moments.Now).ShouldBeSuccess();
        var withdrew = enrollment.DomainEvents.OfType<ParticipantWithdrewDomainEvent>().Single();
        Serves(session);

        await new PublishIntegrationEventWhenParticipantWithdrewDomainEventHandler(_sessions.Object, _publisher.Object)
            .Handle(withdrew, CancellationToken.None);

        _published.Should().BeOfType<ParticipantWithdrewIntegrationEvent>()
            .Which.SeatsTaken.Should().Be(1, "the other participant still holds a seat");
    }

    /// <summary>
    /// A seat that changed in a session that is not published is a defect, and it aborts the save.
    /// </summary>
    [Fact]
    public async Task ASessionThatIsNotPublished_AbortsTheSave()
    {
        var enrolled = new ParticipantEnrolledDomainEvent(
            EnrollmentId.Generate(), TrainingSessionId.Generate(), UserId.Create(Guid.NewGuid()), DeliveryChoice.Onsite);

        var act = () => new PublishIntegrationEventWhenParticipantEnrolledDomainEventHandler(_sessions.Object, _publisher.Object)
            .Handle(enrolled, CancellationToken.None).AsTask();

        await act.Should().ThrowAsync<InvalidOperationException>();
        _published.Should().BeNull();
    }

    private void Serves(TrainingSession session) =>
        _sessions
            .Setup(repository => repository.GetPublishedAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
}
