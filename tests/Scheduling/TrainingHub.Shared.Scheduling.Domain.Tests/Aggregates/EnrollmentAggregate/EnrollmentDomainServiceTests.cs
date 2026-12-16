using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>
/// Behavior covered for <see cref="EnrollmentDomainService"/>: a member enrolls and withdraws, and
/// the seats a session counts stay its active enrollments (ADR 0127).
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
        session.EnrollmentHasBegun.Should().BeTrue();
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
        session.EnrollmentHasBegun.Should().BeTrue("a session promised to somebody once stays frozen");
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
            participant ?? _member,
            asTrainer,
            seat ?? DeliveryChoice.Onsite,
            new ParticipantVerifications(verified),
            new EnrollmentQuestions(alreadyHoldsASeat),
            Moments.Now);
}
