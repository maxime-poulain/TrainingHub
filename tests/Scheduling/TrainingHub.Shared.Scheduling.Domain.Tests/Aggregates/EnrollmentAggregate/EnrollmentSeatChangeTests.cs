using AwesomeAssertions;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>
/// Behavior covered for <see cref="EnrollmentDomainService.ChangeSeat"/>: a participant changes
/// the seat they hold for one day of a session, from the room to the remote room or back, without
/// enrolling again (ADR 0142).
/// </summary>
/// <remarks>
/// Every session here lasts two days, thirty and thirty-one days after <see cref="Moments.Now"/>,
/// and everybody enrolls at <see cref="Moments.Now"/>.
/// </remarks>
public sealed class EnrollmentSeatChangeTests
{
    private static readonly DateTimeOffset FirstDayStart = Moments.Now.AddDays(30);

    /// <summary>
    /// A remote participant takes a seat the room still has that day: the day's count moves, the
    /// other day, the session's number of participants and the enrollment's own seat do not.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_ToTheRoomWithASeatLeft_MovesTheSeatForThatDayAlone()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var (firstDay, secondDay) = Days(session);
        var enrollment = await EnrollAsync(session, DeliveryChoice.Remote);
        var changedAt = Moments.Now.AddDays(1);

        EnrollmentDomainService.ChangeSeat(session, enrollment, firstDay.Id, DeliveryChoice.Onsite, changedAt)
            .ShouldBeSuccess();

        Counted(firstDay.Occupancy).Should().Be(Seats(onsite: 1, remote: 0));
        Counted(secondDay.Occupancy).Should().Be(Seats(onsite: 0, remote: 1));
        Counted(session.Occupancy).Should().Be(Seats(onsite: 0, remote: 1), "a change of seat is not an enrollment");
        enrollment.Seat.Should().Be(DeliveryChoice.Remote, "the seat taken when enrolling is a fact of the past");
        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        var change = enrollment.SeatChanges.Should().ContainSingle().Which;
        change.TrainingOccurrenceId.Should().Be(firstDay.Id);
        change.PreviousSeat.Should().Be(DeliveryChoice.Remote);
        change.NewSeat.Should().Be(DeliveryChoice.Onsite);
        change.ChangedAt.Should().Be(changedAt);
        SeatOn(enrollment, firstDay).Should().Be(DeliveryChoice.Onsite);
        SeatOn(enrollment, secondDay).Should().Be(DeliveryChoice.Remote);
    }

    /// <summary>
    /// A recorded change is announced once, with the day, both seats and the instant, so the trainer
    /// can be told and the participant sent a confirmation (ADR 0143). The session announces nothing:
    /// the change is the enrollment's.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_ThatIsRecorded_IsAnnouncedWithTheDayAndBothSeats()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var (_, secondDay) = Days(session);
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);
        enrollment.ClearDomainEvents();
        session.ClearDomainEvents();
        var changedAt = Moments.Now.AddDays(1);

        EnrollmentDomainService.ChangeSeat(session, enrollment, secondDay.Id, DeliveryChoice.Remote, changedAt)
            .ShouldBeSuccess();

        enrollment.DomainEvents.Should().ContainSingle().Which.Should().Be(
            new ParticipantChangedSeatDomainEvent(
                enrollment.Id,
                session.Id,
                enrollment.Participant,
                OccurrenceSeatChange.Create(secondDay.Id, DeliveryChoice.Onsite, DeliveryChoice.Remote, changedAt).ShouldBeSuccess()));
        enrollment.SeatChanges.Should().ContainSingle().Which.Should().Be(
            enrollment.DomainEvents.OfType<ParticipantChangedSeatDomainEvent>().Single().Change,
            "what is announced is the change the enrollment keeps");
        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// A refused change is announced to nobody.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_ThatIsRefused_AnnouncesNothing()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var (firstDay, _) = Days(session);
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);
        enrollment.ClearDomainEvents();

        EnrollmentDomainService.ChangeSeat(
                session, enrollment, firstDay.Id, DeliveryChoice.Remote, FirstDayStart.AddHours(-47))
            .ShouldContainError(TrainingSessionErrorCodes.SeatChangeTooLate);

        enrollment.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// The room is full that day: the change is refused whole, and nothing moved.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_ToAFullRoom_IsRefusedAndChangesNothing()
    {
        var (session, _) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 2));
        var (firstDay, secondDay) = Days(session);
        await EnrollAsync(session, DeliveryChoice.Onsite);
        await EnrollAsync(session, DeliveryChoice.Onsite);
        var enrollment = await EnrollAsync(session, DeliveryChoice.Remote);

        var result = EnrollmentDomainService.ChangeSeat(session, enrollment, firstDay.Id, DeliveryChoice.Onsite, Moments.Now);

        result.ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
        Counted(firstDay.Occupancy).Should().Be(Seats(onsite: 2, remote: 1));
        Counted(secondDay.Occupancy).Should().Be(Seats(onsite: 2, remote: 1));
        enrollment.SeatChanges.Should().BeEmpty();
    }

    /// <summary>
    /// Leaving the room for the remote room gives the seat in the room back that very day: the next
    /// participant takes it, that day and no other.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_ToTheRemoteRoom_FreesTheSeatInTheRoomThatDay()
    {
        var (session, _) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 2));
        var (firstDay, secondDay) = Days(session);
        var leaving = await EnrollAsync(session, DeliveryChoice.Onsite);
        await EnrollAsync(session, DeliveryChoice.Onsite);
        var waiting = await EnrollAsync(session, DeliveryChoice.Remote);

        EnrollmentDomainService.ChangeSeat(session, leaving, firstDay.Id, DeliveryChoice.Remote, Moments.Now)
            .ShouldBeSuccess();

        Counted(firstDay.Occupancy).Should().Be(Seats(onsite: 1, remote: 2));
        EnrollmentDomainService.ChangeSeat(session, waiting, firstDay.Id, DeliveryChoice.Onsite, Moments.Now)
            .ShouldBeSuccess();
        EnrollmentDomainService.ChangeSeat(session, waiting, secondDay.Id, DeliveryChoice.Onsite, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
        Counted(firstDay.Occupancy).Should().Be(Seats(onsite: 2, remote: 1));
        Counted(secondDay.Occupancy).Should().Be(Seats(onsite: 2, remote: 1));
    }

    /// <summary>
    /// The remote room has no capacity: however many follow remotely, one more leaves the room for
    /// it.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_ToTheRemoteRoom_IsNeverRefusedForWantOfRoom()
    {
        var (session, _) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 2));
        var (firstDay, _) = Days(session);
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);
        for (var remoteParticipant = 0; remoteParticipant < 25; remoteParticipant++)
        {
            await EnrollAsync(session, DeliveryChoice.Remote);
        }

        EnrollmentDomainService.ChangeSeat(session, enrollment, firstDay.Id, DeliveryChoice.Remote, Moments.Now)
            .ShouldBeSuccess();

        Counted(firstDay.Occupancy).Should().Be(Seats(onsite: 0, remote: 26));
        session.Occupancy.Total.Should().Be(26);
    }

    /// <summary>
    /// A seat changes until forty-eight hours before the day starts, that instant included, and not
    /// one second later.
    /// </summary>
    [Theory]
    [InlineData(1, true)]
    [InlineData(0, true)]
    [InlineData(-1, false)]
    public async Task ChangeSeat_AroundTheNotice_IsTakenUntilFortyEightHoursBeforeTheDay(int secondsBeforeTheDeadline, bool taken)
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var (firstDay, _) = Days(session);
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);
        var now = FirstDayStart.AddHours(-48).AddSeconds(-secondsBeforeTheDeadline);

        var result = EnrollmentDomainService.ChangeSeat(session, enrollment, firstDay.Id, DeliveryChoice.Remote, now);

        if (taken)
        {
            result.ShouldBeSuccess();
            SeatOn(enrollment, firstDay).Should().Be(DeliveryChoice.Remote);
        }
        else
        {
            result.ShouldContainError(TrainingSessionErrorCodes.SeatChangeTooLate);
            enrollment.SeatChanges.Should().BeEmpty();
            Counted(firstDay.Occupancy).Should().Be(Seats(onsite: 1, remote: 0));
        }
    }

    /// <summary>
    /// A day that has begun, or is over, keeps the seats it began with.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    public async Task ChangeSeat_OnceTheDayHasBegun_IsRefused(int hoursIntoTheDay)
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var (firstDay, _) = Days(session);
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);

        var result = EnrollmentDomainService.ChangeSeat(
            session, enrollment, firstDay.Id, DeliveryChoice.Remote, FirstDayStart.AddHours(hoursIntoTheDay));

        result.ShouldContainError(TrainingSessionErrorCodes.OccurrenceStarted);
        enrollment.SeatChanges.Should().BeEmpty();
    }

    /// <summary>
    /// Each day is judged on its own: the same instant is too late for the first day and in time
    /// for the second.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_TooLateForOneDay_IsStillTakenForALaterOne()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var (firstDay, secondDay) = Days(session);
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);
        var now = FirstDayStart.AddHours(-47);

        EnrollmentDomainService.ChangeSeat(session, enrollment, firstDay.Id, DeliveryChoice.Remote, now)
            .ShouldContainError(TrainingSessionErrorCodes.SeatChangeTooLate);
        EnrollmentDomainService.ChangeSeat(session, enrollment, secondDay.Id, DeliveryChoice.Remote, now)
            .ShouldBeSuccess();

        SeatOn(enrollment, firstDay).Should().Be(DeliveryChoice.Onsite);
        SeatOn(enrollment, secondDay).Should().Be(DeliveryChoice.Remote);
        Counted(firstDay.Occupancy).Should().Be(Seats(onsite: 1, remote: 0));
        Counted(secondDay.Occupancy).Should().Be(Seats(onsite: 0, remote: 1));
    }

    /// <summary>
    /// A session held in a room alone offers no remote seat to change to, and a remote one no seat
    /// in a room.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangeSeat_ToASeatTheSessionDoesNotOffer_IsRefused(bool heldInARoom)
    {
        var (session, _) = Sessions.PublishedOverTwoDays(heldInARoom ? Deliveries.Onsite() : Deliveries.Remote());
        var (firstDay, _) = Days(session);
        var held = heldInARoom ? DeliveryChoice.Onsite : DeliveryChoice.Remote;
        var enrollment = await EnrollAsync(session, held);

        var result = EnrollmentDomainService.ChangeSeat(session, enrollment, firstDay.Id, held.Other, Moments.Now);

        result.ShouldContainError(TrainingSessionErrorCodes.SeatNotOffered);
        enrollment.SeatChanges.Should().BeEmpty();
        firstDay.Occupancy.TakenFor(held).Should().Be(1);
    }

    /// <summary>
    /// An enrollment its participant withdrew holds no seat to change.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_OfAWithdrawnEnrollment_IsRefused()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var (firstDay, _) = Days(session);
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);
        EnrollmentDomainService.Withdraw(session, enrollment, Moments.Now).ShouldBeSuccess();

        var result = EnrollmentDomainService.ChangeSeat(session, enrollment, firstDay.Id, DeliveryChoice.Remote, Moments.Now);

        result.ShouldContainError(EnrollmentErrorCodes.NotActive);
        firstDay.Occupancy.Should().Be(OccurrenceOccupancy.Empty);
    }

    /// <summary>
    /// A canceled session cancels every day it had: no seat changes in it, and it says so itself,
    /// whether its enrollments have been ended yet or not (ADR 0145).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangeSeat_InACanceledSession_IsRefused(bool enrollmentAlreadyEnded)
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (firstDay, _) = Days(session);
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now))
            .ShouldBeSuccess();
        if (enrollmentAlreadyEnded)
        {
            EnrollmentDomainService.CancelWithItsSession(session, enrollment).ShouldBeSuccess();
        }

        var result = EnrollmentDomainService.ChangeSeat(session, enrollment, firstDay.Id, DeliveryChoice.Remote, Moments.Now);

        result.ShouldContainError(TrainingSessionErrorCodes.Canceled);
        enrollment.SeatChanges.Should().BeEmpty();
        Counted(firstDay.Occupancy).Should().Be(Seats(onsite: 1, remote: 0));
    }

    /// <summary>
    /// A completed session no longer changes: its participant is told so, not that their day has
    /// begun or that their enrollment holds no seat (ADR 0145).
    /// </summary>
    [Fact]
    public async Task ChangeSeat_InACompletedSession_IsRefusedAsCompleted()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var (firstDay, secondDay) = Days(session);
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);
        session.Complete([firstDay.Id, secondDay.Id]).ShouldBeSuccess();

        var result = EnrollmentDomainService.ChangeSeat(session, enrollment, firstDay.Id, DeliveryChoice.Remote, Moments.Now);

        result.ShouldContainError(TrainingSessionErrorCodes.Completed);
        enrollment.SeatChanges.Should().BeEmpty();
        Counted(firstDay.Occupancy).Should().Be(Seats(onsite: 1, remote: 0));
    }

    /// <summary>
    /// Asking for the seat already held succeeds and leaves no trace, however late it is asked:
    /// nothing is recorded, and nothing is announced.
    /// </summary>
    [Theory]
    [InlineData(-720)]
    [InlineData(-47)]
    [InlineData(1)]
    public async Task ChangeSeat_ToTheSeatAlreadyHeld_ChangesNothing(int hoursFromTheStartOfTheDay)
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var (firstDay, _) = Days(session);
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);
        enrollment.ClearDomainEvents();

        var result = EnrollmentDomainService.ChangeSeat(
            session, enrollment, firstDay.Id, DeliveryChoice.Onsite, FirstDayStart.AddHours(hoursFromTheStartOfTheDay));

        result.ShouldBeSuccess();
        enrollment.SeatChanges.Should().BeEmpty();
        enrollment.DomainEvents.Should().BeEmpty();
        Counted(firstDay.Occupancy).Should().Be(Seats(onsite: 1, remote: 0));
    }

    /// <summary>
    /// A participant who changes and changes back holds the seat they enrolled in again, and both
    /// changes are kept, oldest first.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_ThereAndBack_KeepsBothChangesAndTheSeatOfTheStart()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var (firstDay, _) = Days(session);
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);

        EnrollmentDomainService.ChangeSeat(session, enrollment, firstDay.Id, DeliveryChoice.Remote, Moments.Now.AddDays(1))
            .ShouldBeSuccess();
        EnrollmentDomainService.ChangeSeat(session, enrollment, firstDay.Id, DeliveryChoice.Onsite, Moments.Now.AddDays(2))
            .ShouldBeSuccess();

        SeatOn(enrollment, firstDay).Should().Be(DeliveryChoice.Onsite);
        Counted(firstDay.Occupancy).Should().Be(Seats(onsite: 1, remote: 0));
        enrollment.SeatChanges.Select(change => (change.NewSeat, change.ChangedAt)).Should().Equal(
            (DeliveryChoice.Remote, Moments.Now.AddDays(1)),
            (DeliveryChoice.Onsite, Moments.Now.AddDays(2)));
    }

    /// <summary>
    /// The session has no such day: nothing is asked of any other.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_ForADayTheSessionDoesNotHave_IsRefused()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);

        var result = EnrollmentDomainService.ChangeSeat(
            session, enrollment, TrainingOccurrenceId.Generate(), DeliveryChoice.Remote, Moments.Now);

        result.ShouldContainError(TrainingSessionErrorCodes.UnknownOccurrence);
        enrollment.SeatChanges.Should().BeEmpty();
    }

    /// <summary>
    /// An enrollment handed in with another session is a defect of the caller, not a refusal.
    /// </summary>
    [Fact]
    public async Task ChangeSeat_OfAnotherSessionsEnrollment_Throws()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);
        var (another, _) = Sessions.PublishedOverTwoDays();

        var act = () => EnrollmentDomainService.ChangeSeat(
            another, enrollment, Days(another).First.Id, DeliveryChoice.Remote, Moments.Now);

        act.Should().Throw<ArgumentException>();
    }

    /// <summary>
    /// A participant who withdraws gives back, day by day, the seat they held that day: the one
    /// they changed to where they changed, the one they enrolled in elsewhere.
    /// </summary>
    [Fact]
    public async Task Withdraw_AfterAChange_GivesBackTheSeatHeldOnEachDay()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var (firstDay, secondDay) = Days(session);
        var staying = await EnrollAsync(session, DeliveryChoice.Remote);
        var leaving = await EnrollAsync(session, DeliveryChoice.Onsite);
        EnrollmentDomainService.ChangeSeat(session, leaving, firstDay.Id, DeliveryChoice.Remote, Moments.Now)
            .ShouldBeSuccess();

        EnrollmentDomainService.Withdraw(session, leaving, Moments.Now).ShouldBeSuccess();

        Counted(firstDay.Occupancy).Should().Be(Seats(onsite: 0, remote: 1));
        Counted(secondDay.Occupancy).Should().Be(Seats(onsite: 0, remote: 1));
        Counted(session.Occupancy).Should().Be(Seats(onsite: 0, remote: 1));
        staying.Status.Should().Be(EnrollmentStatus.Confirmed);
        leaving.SeatChanges.Should().ContainSingle("what a participant did stays known once they have left");
    }

    /// <summary>
    /// A member enrolls for every day: a seat in the room is refused when the room is full on one
    /// of them, and the remote room still takes them.
    /// </summary>
    [Fact]
    public async Task EnrollAsync_ForARoomFullOnOneDay_IsRefused_AndTheRemoteRoomStillTakesTheMember()
    {
        var (session, _) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 2));
        var (firstDay, secondDay) = Days(session);
        await EnrollAsync(session, DeliveryChoice.Onsite);
        var visiting = await EnrollAsync(session, DeliveryChoice.Remote);
        EnrollmentDomainService.ChangeSeat(session, visiting, firstDay.Id, DeliveryChoice.Onsite, Moments.Now)
            .ShouldBeSuccess();

        var roomResult = await TryEnrollAsync(session, DeliveryChoice.Onsite);
        var remoteResult = await TryEnrollAsync(session, DeliveryChoice.Remote);

        roomResult.ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
        remoteResult.ShouldBeSuccess();
        Counted(firstDay.Occupancy).Should().Be(Seats(onsite: 2, remote: 1));
        Counted(secondDay.Occupancy).Should().Be(Seats(onsite: 1, remote: 2));
    }

    /// <summary>
    /// The room is counted day by day and by nothing else: it takes a member while it has a seat
    /// every day, however many enrolled for it and gave a day back.
    /// </summary>
    [Fact]
    public async Task EnrollAsync_ForARoomWithASeatEveryDay_IsTaken_HoweverManyEnrolledForTheRoom()
    {
        var (session, _) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 2));
        var (firstDay, secondDay) = Days(session);
        var first = await EnrollAsync(session, DeliveryChoice.Onsite);
        var second = await EnrollAsync(session, DeliveryChoice.Onsite);
        EnrollmentDomainService.ChangeSeat(session, first, firstDay.Id, DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        EnrollmentDomainService.ChangeSeat(session, second, secondDay.Id, DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();

        (await TryEnrollAsync(session, DeliveryChoice.Onsite)).ShouldBeSuccess();

        Counted(firstDay.Occupancy).Should().Be(Seats(onsite: 2, remote: 1));
        Counted(secondDay.Occupancy).Should().Be(Seats(onsite: 2, remote: 1));
        Counted(session.Occupancy).Should().Be(Seats(onsite: 3, remote: 0), "the session counts who enrolled in which seat");
    }

    /// <summary>
    /// The room keeps a seat for everybody who sits in it on its fullest day, whichever seat they
    /// enrolled in.
    /// </summary>
    [Fact]
    public async Task ChangeDelivery_BelowTheRoomsFullestDay_IsRefused()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 3));
        var (firstDay, _) = Days(session);
        await EnrollAsync(session, DeliveryChoice.Onsite);
        var visiting = await EnrollAsync(session, DeliveryChoice.Remote);
        EnrollmentDomainService.ChangeSeat(session, visiting, firstDay.Id, DeliveryChoice.Onsite, Moments.Now)
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Hybrid(onsiteSeats: 1), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.CapacityBelowOccupancy);
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Hybrid(onsiteSeats: 2), Moments.Now).ShouldBeSuccess();
    }

    private static (TrainingOccurrence First, TrainingOccurrence Second) Days(TrainingSession session)
    {
        var days = session.Occurrences.OrderBy(occurrence => occurrence.Schedule.StartsAt).ToArray();

        return (days[0], days[1]);
    }

    private static (int Onsite, int Remote) Seats(int onsite, int remote) => (onsite, remote);

    private static (int Onsite, int Remote) Counted(OccurrenceOccupancy occupancy) => (occupancy.Onsite, occupancy.Remote);

    private static (int Onsite, int Remote) Counted(SeatOccupancy occupancy) => (occupancy.Onsite, occupancy.Remote);

    private static DeliveryChoice SeatOn(Enrollment enrollment, TrainingOccurrence day)
        => OccurrenceSeatChange.SeatOn(enrollment.SeatChanges, day.Id, enrollment.Seat);

    private static async Task<Enrollment> EnrollAsync(TrainingSession session, DeliveryChoice seat)
        => (await TryEnrollAsync(session, seat)).ShouldBeSuccess();

    private static Task<Result<Enrollment>> TryEnrollAsync(TrainingSession session, DeliveryChoice seat)
        => EnrollmentDomainService.EnrollAsync(
            session,
            EnrollmentId.Generate(),
            UserId.Create(Guid.NewGuid()),
            participantAsTrainer: null,
            seat,
            new ParticipantVerifications(),
            new EnrollmentQuestions(),
            Moments.Now);
}
