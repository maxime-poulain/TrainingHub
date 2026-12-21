using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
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

    /// <summary>A title keeps the spelling that Catalog supplied and rejects blank or oversized text.</summary>
    [Fact]
    public void EnrollmentTitle_PreservesCaseAndRejectsInvalidText()
    {
        EnrollmentTitle.Create("Practical DDD").ShouldBeSuccess().Should().NotBe(EnrollmentTitle.Create("Practical ddd").ShouldBeSuccess());
        EnrollmentTitle.Create(" ").ShouldContainError(EnrollmentErrorCodes.InvalidTitle);
        EnrollmentTitle.Create(new string('t', EnrollmentTitle.MaximumLength + 1)).ShouldContainError(EnrollmentErrorCodes.InvalidTitle);
    }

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
        enrollment.TitleAtEnrollment.Should().Be(Sessions.Title);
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

    /// <summary>The clock passes the original date without starting the session.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Withdraw_AfterPostponement_ClosesAtTheNextStart(int ticksFromStart)
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = (await EnrollAsync(session)).ShouldBeSuccess();
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, days[0].Id, Moments.Now)
            .ShouldBeSuccess();
        var now = days[1].Schedule.StartsAt.AddTicks(ticksFromStart);

        var result = EnrollmentDomainService.Withdraw(session, enrollment, now);

        if (ticksFromStart < 0)
        {
            result.ShouldBeSuccess();
            enrollment.WithdrawnAt.Should().Be(now);
            session.Occupancy.Total.Should().Be(0);
        }
        else
        {
            result.ShouldContainError(EnrollmentErrorCodes.SessionStarted);
            enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
            session.Occupancy.Total.Should().Be(1);
        }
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

        enrollment.DomainEvents.Should().ContainSingle().Which.Should().Be(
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

    private Task<TrainingHub.Shared.Common.Results.Result<Enrollment>> EnrollAsync(
        TrainingSession session,
        DeliveryChoice? seat = null,
        UserId? participant = null,
        TrainerId? asTrainer = null,
        bool verified = true,
        bool alreadyHoldsASeat = false)
        => EnrollmentDomainService.EnrollAsync(
            session,
            EnrollmentId.Generate(),
            Sessions.Title,
            participant ?? _member,
            asTrainer,
            seat ?? DeliveryChoice.Onsite,
            new ParticipantVerifications(verified),
            new EnrollmentQuestions(alreadyHoldsASeat),
            Moments.Now);
}
