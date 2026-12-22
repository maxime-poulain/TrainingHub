using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>
/// Behavior covered for <see cref="EnrollmentDomainService"/>: a member enrolls and withdraws, the
/// seats a session counts stay its confirmed enrollments (ADR 0127), and a canceled session ends the
/// enrollments it still held (ADR 0135).
/// </summary>
public sealed class EnrollmentDomainServiceTests
{
    private readonly UserId _member = UserId.Create(Guid.NewGuid());

    /// <summary>
    /// A verified member enrolls: a seat is taken, and the enrollment is confirmed at the session's
    /// present price.
    /// </summary>
    [Fact]
    public async Task EnrollAsync_AVerifiedMember_TakesASeatAtThePresentPrice()
    {
        var (session, _) = Sessions.Published();

        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();

        enrollment.TrainingSessionId.Should().Be(session.Id);
        enrollment.Participant.Should().Be(_member);
        enrollment.Seat.Should().Be(DeliveryChoice.Onsite);
        enrollment.AgreedPrice.Should().Be(session.Price);
        enrollment.EnrolledAt.Should().Be(Moments.Now);
        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        enrollment.WithdrawnAt.Should().BeNull();
        session.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(1);
        session.HasEverHadAnEnrollment.Should().BeTrue();
    }

    /// <summary>
    /// The trainer of the session does not enroll in it, and takes no seat.
    /// </summary>
    [Fact]
    public async Task EnrollAsync_TheSessionsOwnTrainer_IsRefused()
    {
        var (session, _) = Sessions.Published();

        var result = await EnrollAsync(session, asTrainer: session.TrainerId);

        result.ShouldContainError(EnrollmentErrorCodes.OwnSession);
        session.Occupancy.Should().Be(SeatOccupancy.Empty);
    }

    /// <summary>
    /// A trainer enrolls in somebody else's session like any member.
    /// </summary>
    [Fact]
    public async Task EnrollAsync_ATrainerInSomebodyElsesSession_IsEnrolled()
        => (await EnrollAsync(Sessions.Published().Session, asTrainer: TrainerId.Generate())).ShouldBeSuccess();

    /// <summary>
    /// A member who never proved their address does not enroll.
    /// </summary>
    [Fact]
    public async Task EnrollAsync_AnUnverifiedMember_IsRefused()
    {
        var (session, _) = Sessions.Published();

        var result = await EnrollAsync(session, verified: false);

        result.ShouldContainError(EnrollmentErrorCodes.UnverifiedParticipant);
        session.Occupancy.Should().Be(SeatOccupancy.Empty);
    }

    /// <summary>
    /// A member who already holds a seat does not take a second one.
    /// </summary>
    [Fact]
    public async Task EnrollAsync_AMemberAlreadyHoldingASeat_IsRefused()
    {
        var (session, _) = Sessions.Published();

        var result = await EnrollAsync(session, alreadyHoldsASeat: true);

        result.ShouldContainError(EnrollmentErrorCodes.AlreadyEnrolled);
        session.Occupancy.Should().Be(SeatOccupancy.Empty);
    }

    /// <summary>
    /// What the session refuses, it refuses in its own words, and nothing is enrolled.
    /// </summary>
    [Fact]
    public async Task EnrollAsync_ASeatTheSessionDoesNotOffer_IsRefusedInTheSessionsWords()
    {
        var (session, _) = Sessions.Published(Deliveries.Onsite());

        var result = await EnrollAsync(session, seat: DeliveryChoice.Remote);

        result.ShouldContainError(TrainingSessionErrorCodes.SeatNotOffered);
    }

    /// <summary>
    /// The last seat goes to one member; the next is told there is none left.
    /// </summary>
    [Fact]
    public async Task EnrollAsync_TheLastSeat_GoesToOneMember()
    {
        // Two seats, the fewest a ready draft's minimum of two allows.
        var (session, _) = Sessions.Published(Deliveries.Onsite(seats: 2));

        (await EnrollAsync(session)).ShouldBeSuccess();
        (await EnrollAsync(session, participant: UserId.Create(Guid.NewGuid()))).ShouldBeSuccess();
        var thirdResult = await EnrollAsync(session, participant: UserId.Create(Guid.NewGuid()));

        thirdResult.ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
        session.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(2);
    }

    /// <summary>
    /// A participant withdraws before the session begins: the seat goes back, the enrollment is
    /// withdrawn for good, and the schedule stays frozen.
    /// </summary>
    [Fact]
    public async Task Withdraw_BeforeTheSessionBegins_GivesTheSeatBack()
    {
        var (session, _) = Sessions.Published();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();
        var later = Moments.Now.AddDays(3);

        EnrollmentDomainService.Withdraw(session, enrollment, later).ShouldBeSuccess();

        enrollment.Status.Should().Be(EnrollmentStatus.Withdrawn);
        enrollment.WithdrawnAt.Should().Be(later);
        session.Occupancy.Should().Be(SeatOccupancy.Empty);
        session.HasEverHadAnEnrollment.Should().BeTrue("a session promised to somebody once stays frozen");
    }

    /// <summary>A departure counts against the minimum only before the close, even ahead of the worker.</summary>
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(1, true)]
    public async Task Withdraw_AroundTheClose_UsesTheCountAtTheClose(long ticks, bool erased)
    {
        var (session, calendar) = Sessions.Published();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();
        (await EnrollAsync(session, participant: UserId.Create(Guid.NewGuid()))).ShouldBeSuccess();
        var close = session.EnrollmentPeriod!.ClosesAt;
        var departure = close.AddTicks(ticks);

        var result = erased
            ? EnrollmentDomainService.WithdrawTheErasedAccount(session, enrollment, departure)
            : EnrollmentDomainService.Withdraw(session, enrollment, departure);

        result.ShouldBeSuccess();
        session.Occupancy.Total.Should().Be(1);
        enrollment.Status.Should().Be(EnrollmentStatus.Withdrawn);
        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, close.AddSeconds(15)).ShouldBeSuccess();
        session.EnrollmentSettled.Should().BeTrue();
        session.Status.Should().Be(ticks < 0 ? TrainingSessionStatus.Canceled : TrainingSessionStatus.Published);
        calendar.Commitments.Should().HaveCount(ticks < 0 ? 0 : 1);
    }

    /// <summary>A withdrawal cannot confirm a session already below its minimum at the close.</summary>
    [Fact]
    public async Task Withdraw_BelowTheMinimumAtTheClose_LeavesCancellationToTheWorker()
    {
        var (session, calendar) = Sessions.Published();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();
        var close = session.EnrollmentPeriod!.ClosesAt;

        EnrollmentDomainService.Withdraw(session, enrollment, close).ShouldBeSuccess();

        session.EnrollmentSettled.Should().BeFalse();
        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, close.AddMinutes(1)).ShouldBeSuccess();
        session.Status.Should().Be(TrainingSessionStatus.Canceled);
        calendar.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// A withdrawn enrollment is not withdrawn twice, and gives back no second seat.
    /// </summary>
    [Fact]
    public async Task Withdraw_TwiceOver_IsRefused_AndGivesNoSecondSeatBack()
    {
        var (session, _) = Sessions.Published();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();
        (await EnrollAsync(session, participant: UserId.Create(Guid.NewGuid()))).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(session, enrollment, Moments.Now).ShouldBeSuccess();

        EnrollmentDomainService.Withdraw(session, enrollment, Moments.Now).ShouldContainError(EnrollmentErrorCodes.NotActive);

        session.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(1, "the other participant still holds theirs");
    }

    /// <summary>
    /// Once the first occurrence has begun, a participant can no longer withdraw.
    /// </summary>
    [Fact]
    public async Task Withdraw_OnceTheSessionHasBegun_IsRefused()
    {
        var (session, _) = Sessions.Published();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();
        var duringTheFirstOccurrence = session.Occurrences.Min(occurrence => occurrence.Schedule.StartsAt).AddMinutes(30);

        EnrollmentDomainService.Withdraw(session, enrollment, duringTheFirstOccurrence)
            .ShouldContainError(EnrollmentErrorCodes.SessionStarted);

        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        session.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(1);
    }

    /// <summary>
    /// A session has begun from the instant its first occurrence starts: a withdrawal one second
    /// earlier is accepted, and one at that very instant is refused.
    /// </summary>
    /// <param name="secondsBeforeTheStart">How long before the first occurrence starts the participant withdraws.</param>
    /// <param name="accepted">Whether the withdrawal is accepted.</param>
    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public async Task Withdraw_AroundTheFirstOccurrencesStart_IsAcceptedOnlyBeforeIt(int secondsBeforeTheStart, bool accepted)
    {
        var (session, _) = Sessions.Published();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();
        var start = session.Occurrences.Min(occurrence => occurrence.Schedule.StartsAt);

        var result = EnrollmentDomainService.Withdraw(session, enrollment, start.AddSeconds(-secondsBeforeTheStart));

        if (accepted)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            result.ShouldContainError(EnrollmentErrorCodes.SessionStarted);
        }
    }

    /// <summary>
    /// An occurrence postponed without a new date has no start left to reach: once its former slot
    /// has begun, a participant still withdraws from the whole session, the seat goes back once on
    /// every occurrence, and a second request finds no seat left to give back (ENR-10, ADR 0183, #309).
    /// </summary>
    [Fact]
    public async Task Withdraw_PastTheFormerStartOfAPostponedOccurrence_GivesTheSeatBackOnce()
    {
        var (session, calendar, enrollment) = await AConfirmedSessionOverTwoDaysAsync();
        var first = FirstOf(session);
        PostponeOnTheEveOfTheSession(session, calendar, first);
        var anHourIntoTheFormerSlot = first.Schedule.StartsAt.AddHours(1);
        enrollment.ClearDomainEvents();

        EnrollmentDomainService.Withdraw(session, enrollment, anHourIntoTheFormerSlot).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(session, enrollment, anHourIntoTheFormerSlot)
            .ShouldContainError(EnrollmentErrorCodes.NotActive);

        enrollment.Status.Should().Be(EnrollmentStatus.Withdrawn);
        enrollment.WithdrawnAt.Should().Be(anHourIntoTheFormerSlot);
        enrollment.DomainEvents.OfType<ParticipantWithdrewDomainEvent>().Should().ContainSingle().Which.Should().Be(
            new ParticipantWithdrewDomainEvent(enrollment.Id, session.Id, _member, DeliveryChoice.Onsite));
        session.Status.Should().Be(TrainingSessionStatus.Published);
        session.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(1, "the other participant still holds theirs");
        session.Occurrences.Should().OnlyContain(occurrence => occurrence.Occupancy.TakenFor(DeliveryChoice.Onsite) == 1);
    }

    /// <summary>
    /// Beside an occurrence postponed without a new date, the session begins with the next occurrence
    /// that still has a start: a withdrawal one tick before it is accepted. At or after that
    /// instant a withdrawal is refused and changes nothing (ENR-10, ENR-11, #309).
    /// </summary>
    /// <param name="ticksFromStart">Signed offset from the next start in ticks.</param>
    /// <param name="accepted">Whether the withdrawal is accepted.</param>
    [Theory]
    [InlineData(-TimeSpan.TicksPerSecond, true)]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public async Task Withdraw_BesideAPostponedOccurrence_IsAcceptedOnlyBeforeTheNextStart(long ticksFromStart, bool accepted)
    {
        var (session, calendar, enrollment) = await AConfirmedSessionOverTwoDaysAsync();
        PostponeOnTheEveOfTheSession(session, calendar, FirstOf(session));
        var nextStart = LastOf(session).Schedule.StartsAt;
        enrollment.ClearDomainEvents();

        var now = nextStart.AddTicks(ticksFromStart);
        var result = EnrollmentDomainService.Withdraw(session, enrollment, now);

        if (accepted)
        {
            result.ShouldBeSuccess();
            enrollment.WithdrawnAt.Should().Be(now);
            enrollment.Status.Should().Be(EnrollmentStatus.Withdrawn);
            session.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(1);
        }
        else
        {
            result.ShouldContainError(EnrollmentErrorCodes.SessionStarted);
            enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
            enrollment.DomainEvents.Should().BeEmpty();
            session.Occurrences.Should().OnlyContain(occurrence => occurrence.Occupancy.TakenFor(DeliveryChoice.Onsite) == 2);
        }
    }

    /// <summary>
    /// While every occurrence awaits a new date the session has not begun, however many former
    /// slots have started: a participant still withdraws (ENR-10, ADR 0183).
    /// </summary>
    [Fact]
    public async Task Withdraw_WhileEveryOccurrenceAwaitsANewDate_GivesTheSeatBack()
    {
        var (session, calendar, enrollment) = await AConfirmedSessionOverTwoDaysAsync();
        PostponeOnTheEveOfTheSession(session, calendar, FirstOf(session));
        PostponeOnTheEveOfTheSession(session, calendar, LastOf(session));
        var anHourIntoTheLastFormerSlot = LastOf(session).Schedule.StartsAt.AddHours(1);

        EnrollmentDomainService.Withdraw(session, enrollment, anHourIntoTheLastFormerSlot).ShouldBeSuccess();

        enrollment.Status.Should().Be(EnrollmentStatus.Withdrawn);
        session.Status.Should().Be(TrainingSessionStatus.Published);
        session.Occurrences.Should().OnlyContain(occurrence => occurrence.Occupancy.TakenFor(DeliveryChoice.Onsite) == 1);
    }

    /// <summary>
    /// An occurrence that begins closes withdrawal, whatever awaits a new date beside it (ENR-11).
    /// </summary>
    [Fact]
    public async Task Withdraw_OnceAnOccurrenceHasBegun_IsRefused_WhateverAwaitsANewDateBesideIt()
    {
        var (session, calendar, enrollment) = await AConfirmedSessionOverTwoDaysAsync();
        PostponeOnTheEveOfTheSession(session, calendar, LastOf(session));
        var duringTheFirstOccurrence = FirstOf(session).Schedule.StartsAt.AddMinutes(30);

        EnrollmentDomainService.Withdraw(session, enrollment, duringTheFirstOccurrence)
            .ShouldContainError(EnrollmentErrorCodes.SessionStarted);

        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        session.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(2);
    }

    /// <summary>
    /// An occurrence that began and was interrupted keeps the session begun wherever it is moved:
    /// with its new date still ahead and the other occurrence awaiting one, nothing left on the
    /// schedule has started, and withdrawal stays closed (ENR-11, ADR 0162, #309).
    /// </summary>
    [Fact]
    public async Task Withdraw_AfterAnInterruptedOccurrenceWasMoved_StaysRefused_WhateverAwaitsANewDateBesideIt()
    {
        var (session, calendar, enrollment) = await AConfirmedSessionOverTwoDaysAsync();
        var first = FirstOf(session);
        var second = LastOf(session);
        PostponeOnTheEveOfTheSession(session, calendar, second);
        var newDate = Moments.ScheduleIn(40);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, first.Id, newDate,
            RescheduleReason.Unforeseen, Cancellations.Trainer, first.Schedule.StartsAt.AddMinutes(30)).ShouldBeSuccess();
        var betweenTheFormerSlotAndTheNewDate = second.Schedule.EndsAt.AddDays(1);
        enrollment.ClearDomainEvents();

        EnrollmentDomainService.Withdraw(session, enrollment, betweenTheFormerSlotAndTheNewDate)
            .ShouldContainError(EnrollmentErrorCodes.SessionStarted);

        first.Schedule.Should().Be(newDate);
        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        enrollment.DomainEvents.Should().BeEmpty();
        session.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(2);
    }

    /// <summary>
    /// A start missed while its trainer awaited cover is postponed by the worker: a withdrawal just
    /// past it is accepted whether the worker ran before or after. Either order leaves the session
    /// published with the seat given back once, and only the instant the postponement is recorded
    /// differs (ENR-10, ADR 0183).
    /// </summary>
    /// <param name="workerFirst">Whether the worker records the postponement before the participant withdraws.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Withdraw_AroundTheSettlementOfAMissedStart_IsAcceptedInEitherOrder(bool workerFirst)
    {
        var (session, _, enrollment) = await AConfirmedSessionOverTwoDaysAsync();
        var first = FirstOf(session);
        var missedStart = first.Schedule.StartsAt;
        session.RequestReplacement([first.Id], missedStart.AddDays(-1)).ShouldBeSuccess();
        if (workerFirst)
        {
            session.ExpireReplacements(missedStart.AddSeconds(15)).ShouldBeSuccess();
        }

        EnrollmentDomainService.Withdraw(session, enrollment, missedStart.AddSeconds(30)).ShouldBeSuccess();

        session.ExpireReplacements(missedStart.AddSeconds(45)).ShouldBeSuccess();
        enrollment.Status.Should().Be(EnrollmentStatus.Withdrawn);
        session.Status.Should().Be(TrainingSessionStatus.Published);
        first.PostponedAt.Should().Be(missedStart.AddSeconds(workerFirst ? 15 : 45));
        session.Occurrences.Should().OnlyContain(occurrence => occurrence.Occupancy.TakenFor(DeliveryChoice.Onsite) == 1);
    }

    /// <summary>
    /// A canceled session answers a withdrawal itself, whether its enrollments have been ended yet or
    /// not: the participant hears that it is canceled, not that their enrollment holds no seat
    /// (ADR 0145).
    /// </summary>
    /// <param name="enrollmentAlreadyEnded">Whether the cancellation already ended the enrollment.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Withdraw_FromACanceledSession_IsRefusedAsCanceled(bool enrollmentAlreadyEnded)
    {
        var (session, calendar) = Sessions.Published();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now))
            .ShouldBeSuccess();
        if (enrollmentAlreadyEnded)
        {
            EnrollmentDomainService.CancelWithItsSession(session, enrollment).ShouldBeSuccess();
        }

        var result = EnrollmentDomainService.Withdraw(session, enrollment, Moments.Now);

        result.ShouldContainError(TrainingSessionErrorCodes.Canceled);
        enrollment.WithdrawnAt.Should().BeNull();
    }

    /// <summary>
    /// A completed session answers a withdrawal itself, however late it is asked: the participant
    /// hears that it is completed, not that it has begun (ADR 0145).
    /// </summary>
    [Fact]
    public async Task Withdraw_FromACompletedSession_IsRefusedAsCompleted()
    {
        var (session, _) = Sessions.Published();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();
        session.Complete([session.OnlyOccurrenceId()]).ShouldBeSuccess();
        var afterTheDay = session.Occurrences.Max(occurrence => occurrence.Schedule.EndsAt).AddDays(1);

        var result = EnrollmentDomainService.Withdraw(session, enrollment, afterTheDay);

        result.ShouldContainError(TrainingSessionErrorCodes.Completed);
        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        session.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(1, "a completed session keeps who held a seat");
    }

    /// <summary>
    /// An enrollment handed in with another session is a defect of the caller, not a refusal.
    /// </summary>
    [Fact]
    public async Task Withdraw_FromAnotherSession_Throws()
    {
        var (session, _) = Sessions.Published();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();
        var (another, _) = Sessions.Published();

        var act = () => EnrollmentDomainService.Withdraw(another, enrollment, Moments.Now);

        act.Should().Throw<ArgumentException>();
    }

    /// <summary>
    /// A session canceled under its participants ends their enrollments at its own instant, and keeps
    /// counting their seats as a record of who held one (ADR 0135).
    /// </summary>
    [Fact]
    public async Task CancelWithItsSession_ACanceledSession_EndsTheEnrollmentAndKeepsTheSeatCounted()
    {
        var (session, calendar) = Sessions.Published();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();
        var canceledAt = Moments.Now.AddDays(2);
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(canceledAt))
            .ShouldBeSuccess();

        EnrollmentDomainService.CancelWithItsSession(session, enrollment).ShouldBeSuccess();

        enrollment.Status.Should().Be(EnrollmentStatus.Canceled);
        enrollment.CanceledAt.Should().Be(canceledAt, "every enrollment the session ended says when it was called off");
        enrollment.WithdrawnAt.Should().BeNull("the participant chose nothing");
        session.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(1, "the seat is not given back to a canceled session");
    }

    /// <summary>
    /// A session that is still on does not end its enrollments.
    /// </summary>
    [Fact]
    public async Task CancelWithItsSession_ASessionStillOn_IsRefused()
    {
        var (session, _) = Sessions.Published();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();

        EnrollmentDomainService.CancelWithItsSession(session, enrollment)
            .ShouldContainError(EnrollmentErrorCodes.SessionNotCanceled);

        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
    }

    /// <summary>
    /// An enrollment its participant already withdrew stays withdrawn: the cancellation found no
    /// seat of theirs to end.
    /// </summary>
    [Fact]
    public async Task CancelWithItsSession_AWithdrawnEnrollment_IsRefusedAndStaysWithdrawn()
    {
        var (session, calendar) = Sessions.Published();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(session, enrollment, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now))
            .ShouldBeSuccess();

        EnrollmentDomainService.CancelWithItsSession(session, enrollment)
            .ShouldContainError(EnrollmentErrorCodes.NotActive);

        enrollment.Status.Should().Be(EnrollmentStatus.Withdrawn);
        enrollment.CanceledAt.Should().BeNull();
    }

    /// <summary>
    /// An enrollment handed in with another session is a defect of the caller, not a refusal.
    /// </summary>
    [Fact]
    public async Task CancelWithItsSession_AnotherSession_Throws()
    {
        var (session, _) = Sessions.Published();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();
        var (another, calendar) = Sessions.Published();
        TrainingSessionPlanningDomainService.Cancel(another, calendar, Cancellations.ByTheTrainer(Moments.Now))
            .ShouldBeSuccess();

        var act = () => EnrollmentDomainService.CancelWithItsSession(another, enrollment);

        act.Should().Throw<ArgumentException>();
    }

    /// <summary>
    /// An enrollment announces its participant and the seat they took (ADR 0136).
    /// </summary>
    [Fact]
    public async Task EnrollAsync_AnnouncesTheParticipantAndTheirSeat()
    {
        var (session, _) = Sessions.Published();

        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();

        enrollment.DomainEvents.Should().ContainSingle().Which.Should().Be(
            new ParticipantEnrolledDomainEvent(enrollment.Id, session.Id, _member, DeliveryChoice.Onsite));
    }

    /// <summary>
    /// A refused enrollment announces nothing, because there is no enrollment to announce.
    /// </summary>
    [Fact]
    public async Task EnrollAsync_Refused_AnnouncesNothing()
    {
        var (session, _) = Sessions.Published();

        (await EnrollAsync(session, verified: false)).ShouldContainError(EnrollmentErrorCodes.UnverifiedParticipant);

        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// A participant who withdraws is announced, with the seat they gave back (ADR 0136).
    /// </summary>
    [Fact]
    public async Task Withdraw_AnnouncesTheParticipantsChoice()
    {
        var (session, _) = Sessions.Published();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();
        enrollment.ClearDomainEvents();

        EnrollmentDomainService.Withdraw(session, enrollment, Moments.Now).ShouldBeSuccess();

        enrollment.DomainEvents.OfType<ParticipantWithdrewDomainEvent>().Should().ContainSingle().Which.Should().Be(
            new ParticipantWithdrewDomainEvent(enrollment.Id, session.Id, _member, DeliveryChoice.Onsite));
    }

    /// <summary>
    /// The seat of an erased account goes back silently: the participant chose nothing (ADR 0136).
    /// </summary>
    [Fact]
    public async Task WithdrawTheErasedAccount_GivesTheSeatBackAndAnnouncesNothing()
    {
        var (session, _) = Sessions.Published();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();
        enrollment.ClearDomainEvents();

        EnrollmentDomainService.WithdrawTheErasedAccount(session, enrollment, Moments.Now).ShouldBeSuccess();

        enrollment.Status.Should().Be(EnrollmentStatus.Withdrawn);
        session.Occupancy.Should().Be(SeatOccupancy.Empty);
        enrollment.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// A refused withdrawal announces nothing.
    /// </summary>
    [Fact]
    public async Task Withdraw_Refused_AnnouncesNothing()
    {
        var (session, _) = Sessions.Published();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();
        enrollment.ClearDomainEvents();
        var duringTheFirstOccurrence = session.Occurrences.Min(occurrence => occurrence.Schedule.StartsAt).AddMinutes(30);

        EnrollmentDomainService.Withdraw(session, enrollment, duringTheFirstOccurrence)
            .ShouldContainError(EnrollmentErrorCodes.SessionStarted);

        enrollment.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// The price agreed stays the one paid for, whatever the session costs later.
    /// </summary>
    [Fact]
    public async Task TheAgreedPrice_IsFrozenInTheEnrollment()
    {
        var (session, _) = Sessions.Published();
        var agreed = session.Price;

        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();

        session.ChangePrice(Price.Create(1m, 21).ShouldBeSuccess())
            .ShouldContainError(TrainingSessionErrorCodes.PriceFrozen);
        enrollment.AgreedPrice.Should().Be(agreed);
    }

    /// <summary>
    /// The title the training carries when the seat is taken is the one the enrollment keeps, and
    /// giving the seat back does not move it (ENR-49, ADR 0185).
    /// </summary>
    [Fact]
    public async Task EnrollAsync_KeepsTheTitleTheTrainingCarries_AndWithdrawingLeavesIt()
    {
        var (session, _) = Sessions.Published();
        var title = AgreedTitle.Create("Practical DDD").ShouldBeSuccess();

        var enrollment = (await EnrollAsync(session, agreedTitle: title)).ShouldBeSuccess();

        enrollment.AgreedTitle.Should().Be(title);
        EnrollmentDomainService.Withdraw(session, enrollment, Moments.Now).ShouldBeSuccess();
        enrollment.AgreedTitle.Should().Be(title);
    }

    /// <summary>
    /// A training the Catalog could not name refuses nothing: the member takes the seat, and the
    /// enrollment keeps no title (ENR-49).
    /// </summary>
    [Fact]
    public async Task EnrollAsync_WithoutATitleToKeep_StillTakesTheSeat()
    {
        var (session, _) = Sessions.Published();

        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();

        enrollment.AgreedTitle.Should().BeNull();
        session.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(1);
    }

    /// <summary>A departure preserves the current sheet, releases later places and happens only once.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Leave_PreservesStartedClassesAndReleasesOnlyRemainingSeats(bool postponed)
    {
        var (session, calendar, enrollment) = await AConfirmedSessionOverTwoDaysAsync();
        var first = FirstOf(session);
        var last = LastOf(session);
        if (postponed)
        {
            PostponeOnTheEveOfTheSession(session, calendar, last);
        }

        enrollment.ClearDomainEvents();
        var now = postponed ? last.Schedule.EndsAt.AddDays(1) : first.Schedule.StartsAt;
        EnrollmentDomainService.Leave(session, enrollment, now).ShouldBeSuccess();
        EnrollmentDomainService.Leave(session, enrollment, now.AddTicks(1)).ShouldContainError(EnrollmentErrorCodes.NotActive);

        enrollment.LeftAt.Should().Be(now);
        enrollment.Status.Should().Be(EnrollmentStatus.Left);
        enrollment.ExclusionMotive.Should().BeNull();
        enrollment.WithdrawnAt.Should().BeNull();
        enrollment.DomainEvents.OfType<ParticipantLeftDomainEvent>().Should().ContainSingle().Which.Should().Be(
            new ParticipantLeftDomainEvent(enrollment.Id, session.Id, enrollment.Participant));
        session.Occupancy.Total.Should().Be(1);
        first.Occupancy.Total.Should().Be(2);
        last.Occupancy.Total.Should().Be(1);
        AttendanceSheet.Open(session, first.Id, [enrollment], now).ShouldBeSuccess()
            .Entries.Should().ContainSingle().Which.EnrollmentId.Should().Be(enrollment.Id);
        if (!postponed)
        {
            AttendanceSheet.Open(session, last.Id, [enrollment], last.Schedule.StartsAt)
                .ShouldBeSuccess().Entries.Should().BeEmpty();
        }
    }

    /// <summary>A departure cannot supersede a concurrent exclusion or cancellation.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Leave_RejectsAStaleRequest(bool excluded)
    {
        var (session, calendar, enrollment) = await AConfirmedSessionOverTwoDaysAsync();
        var now = FirstOf(session).Schedule.StartsAt;
        if (excluded)
        {
            var motive = ExclusionMotive.Create("Theft", "Explained at the meeting").ShouldBeSuccess();
            EnrollmentDomainService.Exclude(session, enrollment, UserId.Generate(), null, true, motive, now)
                .ShouldBeSuccess();
        }
        else
        {
            TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(now))
                .ShouldBeSuccess();
            EnrollmentDomainService.CancelWithItsSession(session, enrollment).ShouldBeSuccess();
        }

        enrollment.ClearDomainEvents();
        EnrollmentDomainService.Leave(session, enrollment, now.AddMinutes(1))
            .ShouldContainError(excluded ? EnrollmentErrorCodes.NotActive : TrainingSessionErrorCodes.Canceled);
        enrollment.Status.Should().Be(excluded ? EnrollmentStatus.Excluded : EnrollmentStatus.Canceled);
        enrollment.LeftAt.Should().BeNull();
        enrollment.DomainEvents.Should().BeEmpty();
        session.Occupancy.Total.Should().Be(2);
    }

    /// <summary>Departure has a different time window from withdrawal.</summary>
    [Fact]
    public async Task Leave_OutsideTeaching_LeavesBothAggregatesUnchanged()
    {
        var (session, _, enrollment) = await AConfirmedSessionOverTwoDaysAsync();
        enrollment.ClearDomainEvents();

        EnrollmentDomainService.Leave(session, enrollment, FirstOf(session).Schedule.StartsAt.AddTicks(-1))
            .ShouldContainError(EnrollmentErrorCodes.SessionNotStarted);
        EnrollmentDomainService.Leave(session, enrollment, LastOf(session).Schedule.EndsAt)
            .ShouldContainError(EnrollmentErrorCodes.SessionOver);

        enrollment.LeftAt.Should().BeNull();
        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        enrollment.DomainEvents.Should().BeEmpty();
        session.Occupancy.Total.Should().Be(2);
        session.Occurrences.Should().OnlyContain(day => day.Occupancy.Total == 2);
    }

    // The session of #309: two occurrences, two participants who met the minimum, and the worker's
    // verdict at the close, so that it stays published whoever leaves afterwards.
    private async Task<(TrainingSession Session, TrainerCalendar Calendar, Enrollment Enrollment)> AConfirmedSessionOverTwoDaysAsync()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();
        (await EnrollAsync(session, participant: UserId.Create(Guid.NewGuid()))).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, session.EnrollmentPeriod!.ClosesAt)
            .ShouldBeSuccess();

        return (session, calendar, enrollment);
    }

    // The trainer postpones one occurrence without a new date the day before the session's first start.
    private static void PostponeOnTheEveOfTheSession(TrainingSession session, TrainerCalendar calendar, TrainingOccurrence occurrence)
        => TrainingSessionPlanningDomainService
            .PostponeWithoutDate(session, calendar, occurrence.Id, FirstOf(session).Schedule.StartsAt.AddDays(-1))
            .ShouldBeSuccess();

    private static TrainingOccurrence FirstOf(TrainingSession session)
        => session.Occurrences.MinBy(occurrence => occurrence.Schedule.StartsAt)!;

    private static TrainingOccurrence LastOf(TrainingSession session)
        => session.Occurrences.MaxBy(occurrence => occurrence.Schedule.StartsAt)!;

    private Task<TrainingHub.Shared.Common.Results.Result<Enrollment>> EnrollAsync(
        TrainingSession session,
        DeliveryChoice? seat = null,
        UserId? participant = null,
        TrainerId? asTrainer = null,
        bool verified = true,
        bool alreadyHoldsASeat = false,
        AgreedTitle? agreedTitle = null)
        => EnrollmentDomainService.EnrollAsync(
            session,
            EnrollmentId.Generate(),
            participant ?? _member,
            asTrainer,
            seat ?? DeliveryChoice.Onsite,
            new ParticipantVerifications(verified),
            new EnrollmentQuestions(alreadyHoldsASeat),
            Moments.Now,
            agreedTitle: agreedTitle);

    /// <summary>A reply concerns the whole session and changes neither minimum nor occupancy.</summary>
    [Fact]
    public async Task Reconfirm_OnlyInTheLastWeek_LeavesTheSeatUntouched()
    {
        var (session, _, enrollment) = await AConfirmedSessionOverTwoDaysAsync();
        var revision = session.FirstScheduleId;
        var start = FirstOf(session).Schedule.StartsAt;
        var occupancy = session.Occupancy;
        var minimum = session.MinimumParticipants;
        enrollment.ClearDomainEvents();
        session.ClearDomainEvents();

        EnrollmentDomainService.Reconfirm(session, enrollment, revision, start.AddDays(-7).AddTicks(-1))
            .ShouldContainError(EnrollmentErrorCodes.ReconfirmationUnavailable);
        enrollment.ReconfirmedScheduleId.Should().BeNull();
        EnrollmentDomainService.Reconfirm(session, enrollment, revision, start.AddDays(-7)).ShouldBeSuccess();
        EnrollmentDomainService.Reconfirm(session, enrollment, revision, start.AddTicks(-1)).ShouldBeSuccess();
        EnrollmentDomainService.Reconfirm(session, enrollment, revision, start)
            .ShouldContainError(EnrollmentErrorCodes.ReconfirmationUnavailable);

        enrollment.ReconfirmedScheduleId.Should().Be(revision);
        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        session.Occupancy.Should().Be(occupancy);
        session.MinimumParticipants.Should().Be(minimum);
        session.DomainEvents.Should().BeEmpty();
        enrollment.DomainEvents.Should().BeEmpty();
    }

    /// <summary>Only a change of the earliest class renews the invitation, even after a return.</summary>
    [Fact]
    public async Task Reconfirm_OnlyTheFirstScheduleInvalidatesTheEarlierReply()
    {
        var (session, calendar, enrollment) = await AConfirmedSessionOverTwoDaysAsync();
        var first = FirstOf(session);
        var original = first.Schedule;
        var revision = session.FirstScheduleId;
        var now = original.StartsAt.AddDays(-6);
        EnrollmentDomainService.Reconfirm(session, enrollment, revision, now).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, LastOf(session).Id,
            Moments.ScheduleIn(45), RescheduleReason.Planned, Cancellations.Trainer, now).ShouldBeSuccess();
        session.FirstScheduleId.Should().Be(revision);

        foreach (var schedule in new[] { Moments.ScheduleIn(31), original })
        {
            TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, first.Id,
                schedule, RescheduleReason.Planned, Cancellations.Trainer, now).ShouldBeSuccess();
            session.FirstScheduleId.Should().NotBe(revision);
            EnrollmentDomainService.Reconfirm(session, enrollment, revision, now)
                .ShouldContainError(EnrollmentErrorCodes.ReconfirmationUnavailable);
            enrollment.ReconfirmedScheduleId.Should().Be(revision);
        }

        EnrollmentDomainService.Reconfirm(session, enrollment, session.FirstScheduleId, now).ShouldBeSuccess();
        enrollment.ReconfirmedScheduleId.Should().Be(session.FirstScheduleId);
    }

    /// <summary>A former slot cannot receive a reply, even from its original holder.</summary>
    [Fact]
    public async Task Reconfirm_PostponementMovesTheRequestToTheNextDatedClass()
    {
        var (session, calendar, enrollment) = await AConfirmedSessionOverTwoDaysAsync();
        var now = FirstOf(session).Schedule.StartsAt.AddDays(-1);
        var original = session.FirstScheduleId;
        EnrollmentDomainService.Reconfirm(session, enrollment, original, now).ShouldBeSuccess();

        PostponeOnTheEveOfTheSession(session, calendar, FirstOf(session));
        var remaining = session.FirstScheduleId;
        remaining.Should().NotBe(original);
        EnrollmentDomainService.Reconfirm(session, enrollment, original, now)
            .ShouldContainError(EnrollmentErrorCodes.ReconfirmationUnavailable);
        EnrollmentDomainService.Reconfirm(session, enrollment, remaining, now).ShouldBeSuccess();

        PostponeOnTheEveOfTheSession(session, calendar, LastOf(session));
        session.FirstScheduledStart.Should().BeNull();
        session.FirstScheduleId.Should().NotBe(remaining);
        EnrollmentDomainService.Reconfirm(session, enrollment, session.FirstScheduleId, now)
            .ShouldContainError(EnrollmentErrorCodes.ReconfirmationUnavailable);
        enrollment.ReconfirmedScheduleId.Should().Be(remaining);
    }
}
