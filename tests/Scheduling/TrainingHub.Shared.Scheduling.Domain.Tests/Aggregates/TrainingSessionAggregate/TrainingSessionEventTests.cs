using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Behavior covered for what a <c>TrainingSession</c> announces: a cancellation, whoever decided
/// it, and a moved day, each with its category and never its note (ADR 0132).
/// </summary>
public sealed class TrainingSessionEventTests
{
    private static readonly UserId Trainer = UserId.Generate();
    private static readonly DateTimeOffset Start = Moments.Now.AddDays(30);

    /// <summary>
    /// A cancellation by the trainer, is announced with its cause and the session's first day.
    /// </summary>
    [Fact]
    public void Cancel_ByTheTrainer_IsAnnouncedWithItsCauseAndTheFirstDay()
    {
        var (session, calendar) = Sessions.Published();
        var firstDay = session.Occurrences.Single().Schedule;
        var note = CancellationNote.Create("Taken ill.").ShouldBeSuccess();
        var cancellation = SessionCancellation.Create(
            CancellationCause.TrainerUnavailable.Name, Cancellations.Trainer, Moments.Now, note).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.Cancel(session, calendar, cancellation).ShouldBeSuccess();

        var canceled = session.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<TrainingSessionCanceledDomainEvent>().Subject;
        canceled.TrainingSessionId.Should().Be(session.Id);
        canceled.TrainingId.Should().Be(session.TrainingId);
        canceled.TrainerId.Should().Be(session.TrainerId);
        canceled.Cause.Should().Be(CancellationCause.TrainerUnavailable);
        canceled.FirstOccurrence.Should().Be(firstDay, "participants know a session by the day it begins");
    }

    /// <summary>
    /// A cancellation the system decides, is announced the same way, with the system's cause.
    /// </summary>
    /// <remarks>
    /// The settlement of a session below its minimum reaches <c>Cancel</c> like the trainer does,
    /// which is why the event is raised there and not by each caller.
    /// </remarks>
    [Fact]
    public void SettleEnrollment_BelowTheMinimum_IsAnnouncedWithTheSystemsCause()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, Moments.Now.AddDays(21))
            .ShouldBeSuccess();

        session.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<TrainingSessionCanceledDomainEvent>()
            .Which.Cause.Should().Be(CancellationCause.BelowMinimum);
    }

    /// <summary>
    /// A refused cancellation, announces nothing.
    /// </summary>
    [Fact]
    public void Cancel_ADraft_IsRefused_AndAnnouncesNothing()
    {
        var (session, calendar) = Sessions.ReadyDraft();

        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now))
            .ShouldContainError(TrainingSessionErrorCodes.NotPublished);

        session.DomainEvents.Should().BeEmpty("a cancellation that did not happen tells nobody anything");
    }

    /// <summary>
    /// A moved day, is announced with both schedules and its reason.
    /// </summary>
    [Fact]
    public void RescheduleOccurrence_IsAnnouncedWithBothSchedulesAndItsReason()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        var occurrenceId = session.OnlyOccurrenceId();
        var previous = session.Occurrences.Single().Schedule;
        var next = Moments.ScheduleIn(days: 37);
        var note = RescheduleNote.Create("The room is being renovated that week.").ShouldBeSuccess();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar, occurrenceId, next, RescheduleReason.Planned, Trainer, Start.AddHours(-48), note)
            .ShouldBeSuccess();

        var rescheduled = session.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<TrainingOccurrenceRescheduledDomainEvent>().Subject;
        rescheduled.TrainingSessionId.Should().Be(session.Id);
        rescheduled.TrainingId.Should().Be(session.TrainingId);
        rescheduled.TrainingOccurrenceId.Should().Be(occurrenceId);
        rescheduled.PreviousSchedule.Should().Be(previous);
        rescheduled.NewSchedule.Should().Be(next);
        rescheduled.Reason.Should().Be(RescheduleReason.Planned);
    }

    /// <summary>
    /// A refused move, announces nothing.
    /// </summary>
    [Fact]
    public void RescheduleOccurrence_Refused_AnnouncesNothing()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar,
                session.OnlyOccurrenceId(), Moments.ScheduleIn(days: 37), RescheduleReason.Planned, Trainer,
                Start.AddHours(-1))
            .ShouldContainError(TrainingSessionErrorCodes.RescheduleNoticeTooShort);

        session.DomainEvents.Should().BeEmpty();
    }
    /// <summary>
    /// A remote room changed once somebody holds a seat, is announced with the session and its
    /// training, and never with the room itself (ADR 0139).
    /// </summary>
    /// <param name="url">The room's new address.</param>
    /// <param name="instructions">The room's new instructions, if any.</param>
    [Theory]
    [InlineData("https://meet.example.com/room-2", null)]
    [InlineData("https://meet.example.com/room-1", "Code 4521.")]
    public void ChangeDelivery_ANewRemoteRoomAfterTheFirstSeat_IsAnnounced(string url, string? instructions)
    {
        var (session, calendar) = Sessions.WithAnEnrollment(Deliveries.Remote());
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, RemoteIn(url, instructions), Moments.Now).ShouldBeSuccess();

        session.DomainEvents.Should().ContainSingle().Which.Should().Be(
            new RemoteAccessChangedDomainEvent(session.Id, session.TrainingId));
    }

    /// <summary>A refused venue change cannot trigger an alert, even when the remote room also changes.</summary>
    [Fact]
    public void ChangeDelivery_AFrozenVenue_AnnouncesNothing()
    {
        var (session, calendar) = Sessions.WithAnEnrollment(Deliveries.Hybrid());
        var changed = DeliveryConfiguration.Create(
            DeliveryMode.Hybrid, Deliveries.Location("Avenue Louise 54"), Deliveries.Seats(10),
            Deliveries.RemoteRoom("https://meet.example.com/room-2")).ShouldBeSuccess();
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, changed, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.DeliveryFrozen);

        session.Delivery.Should().Be(Deliveries.Hybrid());
        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// The same remote room beside a bigger room, announces nothing: nobody has a new way in.
    /// </summary>
    [Fact]
    public void ChangeDelivery_TheSameRemoteRoom_AnnouncesNothing()
    {
        var (session, calendar) = Sessions.WithAnEnrollment(Deliveries.Hybrid());
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Hybrid(onsiteSeats: 20), Moments.Now).ShouldBeSuccess();

        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// A new room before the first seat, or on a draft, announces nothing: nobody is there to tell.
    /// </summary>
    /// <param name="published">Whether the session is published.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ChangeDelivery_ANewRemoteRoomBeforeTheFirstSeat_AnnouncesNothing(bool published)
    {
        var (session, calendar) = published ? Sessions.Published(Deliveries.Remote()) : Sessions.ReadyDraft(Deliveries.Remote());
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, RemoteIn("https://meet.example.com/room-2", null), Moments.Now).ShouldBeSuccess();

        session.DomainEvents.Should().BeEmpty();
    }

    private static DeliveryConfiguration RemoteIn(string url, string? instructions)
        => DeliveryConfiguration.Create(
                DeliveryMode.Remote,
                remoteAccess: RemoteAccess.Create(
                        url,
                        instructions is null ? null : AccessInstructions.Create(instructions).ShouldBeSuccess())
                    .ShouldBeSuccess())
            .ShouldBeSuccess();
}
