using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Behavior covered for the seats of a <c>TrainingSession</c>, and for what the first one taken
/// freezes.
/// </summary>
public sealed class TrainingSessionSeatTests
{
    /// <summary>
    /// Reserve seat, a free seat during enrollment, takes it and marks that enrollment has begun.
    /// </summary>
    [Fact]
    public void ReserveSeat_AFreeSeatDuringEnrollment_RecordsTheFirstEnrollment()
    {
        var (session, _) = Sessions.Published(Deliveries.Hybrid());

        session.ReserveSeat(DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();

        session.Occupancy.TakenFor(DeliveryChoice.Remote).Should().Be(1);
        session.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(0);
        session.HasEverHadAnEnrollment.Should().BeTrue();
    }

    /// <summary>
    /// Reserve seat, a draft, is refused.
    /// </summary>
    [Fact]
    public void ReserveSeat_ADraft_IsRefused()
    {
        Sessions.ReadyDraft().Session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.NotPublished);
    }

    /// <summary>
    /// Reserve seat, outside the enrollment period, is refused on either side of it.
    /// </summary>
    [Fact]
    public void ReserveSeat_OutsideTheEnrollmentPeriod_IsRefusedOnEitherSideOfIt()
    {
        var (session, _) = Sessions.Published();

        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now.AddDays(-8))
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentNotOpen);
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now.AddDays(20))
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentClosed);

        session.HasEverHadAnEnrollment.Should().BeFalse();
    }

    /// <summary>
    /// Reserve seat, a kind of seat the session does not offer, is refused.
    /// </summary>
    [Fact]
    public void ReserveSeat_AKindOfSeatTheSessionDoesNotOffer_IsRefused()
    {
        Sessions.Published(Deliveries.Onsite()).Session.ReserveSeat(DeliveryChoice.Remote, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.SeatNotOffered);
    }

    /// <summary>
    /// Reserve seat, a full room, is refused while the remote room still seats.
    /// </summary>
    /// <remarks>
    /// The room being full does not close a hybrid session: the remote room takes whoever asks, and
    /// a remote participant does not seat anybody in the room.
    /// </remarks>
    [Fact]
    public void ReserveSeat_AFullRoom_IsRefusedWhileTheRemoteRoomStillSeats()
    {
        var (session, _) = Sessions.Published(Deliveries.Hybrid(onsiteSeats: 1));
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();

        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
        session.ReserveSeat(DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();

        session.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(1);
        session.Occupancy.TakenFor(DeliveryChoice.Remote).Should().Be(1);
    }

    /// <summary>
    /// Reserve seat, a remote one, is never refused for want of room: only the room has a capacity.
    /// </summary>
    [Fact]
    public void ReserveSeat_ARemoteSeat_IsNeverRefusedForWantOfRoom()
    {
        var (session, _) = Sessions.Published(Deliveries.Remote());

        for (var participant = 0; participant < 250; participant++)
        {
            session.ReserveSeat(DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        }

        session.Occupancy.Remote.Should().Be(250);
    }

    /// <summary>
    /// Release seat, a taken seat, frees it and leaves the schedule frozen.
    /// </summary>
    [Fact]
    public void ReleaseSeat_ATakenSeat_FreesItAndLeavesTheScheduleFrozen()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        session.ReleaseSeat(DeliveryChoice.Onsite, [], Moments.Now).ShouldBeSuccess();

        session.Occupancy.Should().Be(SeatOccupancy.Empty);
        session.HasEverHadAnEnrollment.Should().BeTrue();
        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, session.OnlyOccurrenceId(), Moments.ScheduleIn(days: 35), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.ScheduleFrozen);
    }

    /// <summary>
    /// Release seat, no seat of that kind taken, is refused.
    /// </summary>
    [Fact]
    public void ReleaseSeat_NoSeatOfThatKindTaken_IsRefused()
    {
        var (session, _) = Sessions.WithAnEnrollment(Deliveries.Hybrid());

        session.ReleaseSeat(DeliveryChoice.Remote, [], Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.NoSeatToRelease);
    }

    /// <summary>
    /// The first enrollment, freezes the schedule.
    /// </summary>
    [Fact]
    public void TheFirstEnrollment_FreezesTheSchedule()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        var occurrenceId = session.OnlyOccurrenceId();
        var before = session.Occurrences.Single().Schedule;

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, occurrenceId, Moments.ScheduleIn(days: 35), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.ScheduleFrozen);
        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 36), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.ScheduleFrozen);
        TrainingSessionPlanningDomainService.RemoveOccurrence(session, calendar, occurrenceId)
            .ShouldContainError(TrainingSessionErrorCodes.ScheduleFrozen);

        session.Occurrences.Should().ContainSingle().Which.Schedule.Should().Be(before);
    }

    /// <summary>
    /// The first enrollment, freezes the enrollment period and the minimum.
    /// </summary>
    [Fact]
    public void TheFirstEnrollment_FreezesTheEnrollmentPeriodAndTheMinimum()
    {
        var (session, _) = Sessions.WithAnEnrollment();

        session.ChangeEnrollmentPeriod(EnrollmentPeriod.Create(Moments.Now, Moments.Now.AddDays(5)).ShouldBeSuccess(), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentPeriodFrozen);
        session.ChangeMinimumParticipants(MinimumParticipants.Create(3).ShouldBeSuccess())
            .ShouldContainError(TrainingSessionErrorCodes.MinimumParticipantsFrozen);

        session.EnrollmentPeriod.Should().Be(Moments.OpenEnrollment());
        session.MinimumParticipants!.Count.Should().Be(2, "the minimum the session was published with stays");
    }

    /// <summary>
    /// The first enrollment, freezes the delivery mode and the place.
    /// </summary>
    [Fact]
    public void TheFirstEnrollment_FreezesTheDeliveryModeAndThePlace()
    {
        var (session, calendar) = Sessions.WithAnEnrollment(Deliveries.Onsite());
        var elsewhere = DeliveryConfiguration
            .Create(DeliveryMode.Onsite, Deliveries.Location("Avenue Louise 54"), Deliveries.Seats(10))
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Hybrid(), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.DeliveryFrozen);
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, elsewhere, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.DeliveryFrozen);

        session.Delivery.Should().Be(Deliveries.Onsite());
    }

    /// <summary>
    /// Cover for an occurrence freezes the delivery mode and the place before anybody enrolls,
    /// whether an absence awaits a colleague or a colleague has been invited, so nobody is asked to
    /// teach elsewhere than what they accepted (SES-17).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CoverForAnOccurrence_FreezesTheDeliveryModeAndThePlace(bool colleagueInvited)
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid());
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Onsite(), Moments.Now)
            .ShouldBeSuccess();
        var elsewhere = DeliveryConfiguration
            .Create(DeliveryMode.Onsite, Deliveries.Location("Avenue Louise 54"), Deliveries.Seats(10))
            .ShouldBeSuccess();
        var last = session.Occurrences.MaxBy(occurrence => occurrence.Schedule.StartsAt)!;

        var cover = colleagueInvited
            ? TrainingSessionPlanningDomainService.ProposeReplacement(
                session, TrainerCalendar.OpenFor(TrainerId.Generate()), UserId.Generate(), [last.Id], Moments.Now)
            : session.RequestReplacement([last.Id], Moments.Now);
        cover.ShouldBeSuccess();

        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Hybrid(), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.DeliveryFrozen);
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, elsewhere, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.DeliveryFrozen);
        session.Delivery.Should().Be(Deliveries.Onsite());
    }

    /// <summary>
    /// After the first enrollment, a capacity may grow but not fall below the seats taken.
    /// </summary>
    [Fact]
    public void AfterTheFirstEnrollment_ACapacityMayGrowButNotFallBelowTheSeatsTaken()
    {
        var (session, calendar) = Sessions.Published(Deliveries.Onsite(seats: 10));
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Onsite(seats: 1), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.CapacityBelowOccupancy);
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Onsite(seats: 2), Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Onsite(seats: 25), Moments.Now).ShouldBeSuccess();

        session.Delivery!.OnsiteCapacity!.Seats.Should().Be(25);
    }

    /// <summary>
    /// After the first enrollment, the address of the remote room may still change.
    /// </summary>
    [Fact]
    public void AfterTheFirstEnrollment_TheAddressOfTheRemoteRoomMayStillChange()
    {
        var (session, calendar) = Sessions.WithAnEnrollment(Deliveries.Remote());
        var moved = DeliveryConfiguration
            .Create(
                DeliveryMode.Remote,
                remoteAccess: Deliveries.RemoteRoom("https://meet.example.com/room-2"))
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, moved, Moments.Now).ShouldBeSuccess();

        session.Delivery!.RemoteAccess!.Url.Should().Be(new Uri("https://meet.example.com/room-2"));
    }

    /// <summary>
    /// A seat taken is taken for every day of the session, and given back for every one of them.
    /// </summary>
    [Fact]
    public void ReserveSeat_ThenReleaseSeat_CountsTheSeatOnEveryDay()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();

        session.ReserveSeat(DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();

        session.Occurrences.Should().OnlyContain(occurrence => occurrence.Occupancy.Remote == 1);
        session.ReleaseSeat(DeliveryChoice.Remote, [], Moments.Now).ShouldBeSuccess();
        session.Occurrences.Should().OnlyContain(occurrence => occurrence.Occupancy == SeatOccupancy.Empty);
    }

    /// <summary>
    /// A seat nobody holds that day is not moved: no count ever falls below zero.
    /// </summary>
    [Fact]
    public void MoveSeat_FromASeatNobodyHoldsThatDay_IsRefused()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        var day = session.Occurrences.First();

        session.MoveSeat(day.Id, DeliveryChoice.Remote, DeliveryChoice.Onsite, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.NoSeatToRelease);

        day.Occupancy.Onsite.Should().Be(1);
        day.Occupancy.Remote.Should().Be(0);
    }

    /// <summary>
    /// A seat given back for a day it was never held in is refused whole: the session's own count
    /// stays as it was.
    /// </summary>
    [Fact]
    public void ReleaseSeat_ForADayHeldInASeatNobodyHolds_IsRefusedWhole()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();

        session.ReleaseSeat(DeliveryChoice.Onsite, [session.Occurrences.First().Id], Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.NoSeatToRelease);

        session.Occupancy.Onsite.Should().Be(1);
        session.Occurrences.Should().OnlyContain(occurrence => occurrence.Occupancy.Onsite == 1);
    }

    /// <summary>
    /// A draft holds no seat to move.
    /// </summary>
    [Fact]
    public void MoveSeat_OfADraft_IsRefused()
    {
        var (session, _) = Sessions.ReadyDraft(Deliveries.Hybrid());

        session.MoveSeat(session.OnlyOccurrenceId(), DeliveryChoice.Onsite, DeliveryChoice.Remote, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.NotPublished);
    }
}
