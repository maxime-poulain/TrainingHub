using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.EventHandlers;

/// <summary>
/// How a seat taken, given back or changed for one day becomes the fact Scheduling publishes: the
/// enrollment's event, with the session read as the change left it (ADR 0136, ADR 0143).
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

    /// <summary>One trainer covering two affected days receives one notice of the departure.</summary>
    [Fact]
    public async Task Leave_PublishesOncePerAffectedTrainer()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var enrollment = PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));
        var start = session.Occurrences.Min(day => day.Schedule.StartsAt);
        EnrollmentDomainService.Leave(session, enrollment, start).ShouldBeSuccess();
        var left = enrollment.DomainEvents.OfType<ParticipantLeftDomainEvent>().Single();
        Serves(session);

        var enrollments = new Mock<IEnrollmentRepository>();
        enrollments.Setup(repository => repository.GetByIdAsync(enrollment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(enrollment);
        await new PublishIntegrationEventWhenParticipantLeftDomainEventHandler(
                enrollments.Object, _sessions.Object, _publisher.Object)
            .Handle(left, CancellationToken.None);

        _publisher.Verify(publisher => publisher.PublishAsync(
            It.IsAny<IntegrationEvent>(), It.IsAny<CancellationToken>()), Times.Once());
        _published.Should().Be(new ParticipantLeftIntegrationEvent(
            enrollment.Id.Value, session.Id.Value, session.TrainingId.Value, session.TrainerId.Value,
            enrollment.Participant.Value, start));
    }

    /// <summary>A declined class is published as it stood when declined, to its session's trainer (NOT-37).</summary>
    [Fact]
    public async Task ADeclinedClass_IsPublishedWithTheScheduleDeclined()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));
        var day = session.Occurrences.First();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, day.Id, Moments.ScheduleIn(40),
            RescheduleReason.Planned, UserId.Generate(), Moments.Now.AddMinutes(1)).ShouldBeSuccess();
        EnrollmentDomainService.DeclineOccurrence(session, enrollment, day.Id, day.Schedule.StartsAt, Moments.Now.AddHours(1))
            .ShouldBeSuccess();
        var declined = enrollment.DomainEvents.OfType<ParticipantDeclinedOccurrenceDomainEvent>().Single();
        var handler = new PublishIntegrationEventWhenParticipantDeclinedOccurrenceDomainEventHandler(_sessions.Object, _publisher.Object);

        var unknown = async () => await handler.Handle(declined, CancellationToken.None);
        await unknown.Should().ThrowAsync<InvalidOperationException>();
        Serves(session);
        await handler.Handle(declined, CancellationToken.None);

        _published.Should().Be(new ParticipantDeclinedOccurrenceIntegrationEvent(
            enrollment.Id.Value, session.Id.Value, day.Id.Value, session.TrainingId.Value, session.TrainerId.Value,
            enrollment.Participant.Value, day.Schedule.StartsAt, day.Schedule.EndsAt));
    }

    /// <summary>
    /// A break is published when it is asked for, answered and ended early, with the dates the
    /// participant was shown and the first class given back (NOT-39).
    /// </summary>
    [Fact]
    public async Task ABreak_IsPublishedAtEachOfItsSteps()
    {
        var (session, calendar) = Sessions.PublishedWeekly();
        var enrollment = PublishedSessions.Enroll(session, UserId.Generate());
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        BreakOccurrence Shown(int day) => BreakOccurrence.Create(days[day].Id, days[day].Schedule.StartsAt).ShouldBeSuccess();
        var (missed, back) = (Shown(1), Shown(3));
        EnrollmentDomainService.RequestBreak(session, enrollment, [missed, Shown(2)], back, Moments.Now).ShouldBeSuccess();
        EnrollmentDomainService.DecideBreak(session, enrollment, session.TrainerId, Moments.Now, true, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, days[1].Id, Moments.Now).ShouldBeSuccess();
        EnrollmentDomainService.ReturnFromBreak(session, enrollment, Moments.Now).ShouldBeSuccess();
        var requested = enrollment.DomainEvents.OfType<ParticipationBreakRequestedDomainEvent>().Single();
        var decided = enrollment.DomainEvents.OfType<ParticipationBreakDecidedDomainEvent>().Single();
        var returned = enrollment.DomainEvents.OfType<ParticipantReturnedFromBreakDomainEvent>().Single();
        var request = new PublishIntegrationEventWhenParticipationBreakRequestedDomainEventHandler(_sessions.Object, _publisher.Object);
        var decision = new PublishIntegrationEventWhenParticipationBreakDecidedDomainEventHandler(_sessions.Object, _publisher.Object);
        var comeback = new PublishIntegrationEventWhenParticipantReturnedFromBreakDomainEventHandler(_sessions.Object, _publisher.Object);
        foreach (var unread in new Func<Task>[]
                 {
                     async () => await request.Handle(requested, CancellationToken.None),
                     async () => await decision.Handle(decided, CancellationToken.None),
                     async () => await comeback.Handle(returned, CancellationToken.None)
                 })
        {
            await unread.Should().ThrowAsync<InvalidOperationException>();
        }

        Serves(session);
        var (id, participant) = (enrollment.Id.Value, enrollment.Participant.Value);

        await request.Handle(requested, CancellationToken.None);
        _published.Should().Be(new ParticipationBreakRequestedIntegrationEvent(
            id, session.Id.Value, session.TrainingId.Value, session.TrainerId.Value, participant, 2, missed.StartsAt, back.StartsAt));
        await decision.Handle(decided, CancellationToken.None);
        _published.Should().Be(new ParticipationBreakDecidedIntegrationEvent(
            id, session.Id.Value, session.TrainingId.Value, participant, true, 2, missed.StartsAt, back.StartsAt));
        await comeback.Handle(returned, CancellationToken.None);
        _published.Should().Be(new ParticipantReturnedFromBreakIntegrationEvent(
            id, session.Id.Value, session.TrainingId.Value, session.TrainerId.Value, participant, 2, days[2].Schedule.StartsAt),
            "the postponed class has no date to announce");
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
    /// ENR-53. A seat taken or given back while occurrences await a new date is published with the
    /// first start that still stands, and with none while every occurrence awaits its own: a former
    /// slot is announced to nobody as the day the session begins (ADR 0186).
    /// </summary>
    /// <param name="everyDayPostponed">Whether the second day lost its date as well.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASeatTakenOrGivenBack_WhileOccurrencesAwaitANewDate_IsPublishedWithTheFirstStartThatStillStands(
        bool everyDayPostponed)
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(occurrence => occurrence.Schedule.StartsAt).ToArray();
        foreach (var day in everyDayPostponed ? days : days[..1])
        {
            TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, day.Id, Moments.Now).ShouldBeSuccess();
        }

        DateTimeOffset? firstStartThatStands = everyDayPostponed ? null : days[1].Schedule.StartsAt;
        var enrollment = PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));
        Serves(session);

        await new PublishIntegrationEventWhenParticipantEnrolledDomainEventHandler(_sessions.Object, _publisher.Object)
            .Handle(enrollment.DomainEvents.OfType<ParticipantEnrolledDomainEvent>().Single(), CancellationToken.None);
        var enrolled = _published.Should().BeOfType<ParticipantEnrolledIntegrationEvent>().Subject;

        EnrollmentDomainService.Withdraw(session, enrollment, Moments.Now).ShouldBeSuccess();
        await new PublishIntegrationEventWhenParticipantWithdrewDomainEventHandler(_sessions.Object, _publisher.Object)
            .Handle(enrollment.DomainEvents.OfType<ParticipantWithdrewDomainEvent>().Single(), CancellationToken.None);
        var withdrew = _published.Should().BeOfType<ParticipantWithdrewIntegrationEvent>().Subject;

        enrolled.StartsAt.Should().Be(firstStartThatStands);
        withdrew.StartsAt.Should().Be(firstStartThatStands);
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

    /// <summary>
    /// A change of seat for one day, is published with that day, both seats and the room as the
    /// change left it on that day, whatever the other days hold (ADR 0143).
    /// </summary>
    [Fact]
    public async Task AChangeOfSeat_IsPublishedWithItsDayAndTheRoomOfThatDay()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(occurrence => occurrence.Schedule.StartsAt).ToArray();
        var participant = UserId.Create(Guid.NewGuid());
        var enrollment = PublishedSessions.Enroll(session, participant);
        PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));
        var changedAt = Moments.Now.AddHours(1);
        EnrollmentDomainService.ChangeSeat(session, enrollment, days[1].Id, DeliveryChoice.Remote, changedAt).ShouldBeSuccess();
        var changed = enrollment.DomainEvents.OfType<ParticipantChangedSeatDomainEvent>().Single();
        Serves(session);

        await new PublishIntegrationEventWhenParticipantChangedSeatDomainEventHandler(_sessions.Object, _publisher.Object)
            .Handle(changed, CancellationToken.None);

        _published.Should().Be(new ParticipantChangedSeatIntegrationEvent(
            enrollment.Id.Value,
            session.Id.Value,
            days[1].Id.Value,
            session.TrainingId.Value,
            session.TrainerId.Value,
            participant.Value,
            "Onsite",
            "Remote",
            1,
            session.Delivery!.OnsiteCapacity!.Seats,
            days[1].Schedule.StartsAt,
            days[1].Schedule.EndsAt,
            changedAt));
        days[0].Occupancy.Onsite.Should().Be(2, "the other day still seats both in the room, and is not what the fact counts");
    }

    /// <summary>
    /// A seat that changed in a session that is not published, or for a day the session does not
    /// have, is a defect, and it aborts the save.
    /// </summary>
    /// <param name="sessionIsPublished">Whether the session the event names is a published one.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AChangeOfSeat_NowhereItCanHaveHappened_AbortsTheSave(bool sessionIsPublished)
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        Serves(session);

        var changed = new ParticipantChangedSeatDomainEvent(
            EnrollmentId.Generate(),
            sessionIsPublished ? session.Id : TrainingSessionId.Generate(),
            UserId.Create(Guid.NewGuid()),
            OccurrenceSeatChange.Create(TrainingOccurrenceId.Generate(), DeliveryChoice.Onsite, DeliveryChoice.Remote, Moments.Now)
                .ShouldBeSuccess());

        var act = () => new PublishIntegrationEventWhenParticipantChangedSeatDomainEventHandler(_sessions.Object, _publisher.Object)
            .Handle(changed, CancellationToken.None).AsTask();

        await act.Should().ThrowAsync<InvalidOperationException>();
        _published.Should().BeNull();
    }

    private void Serves(TrainingSession session) =>
        _sessions
            .Setup(repository => repository.GetPublishedAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
}
