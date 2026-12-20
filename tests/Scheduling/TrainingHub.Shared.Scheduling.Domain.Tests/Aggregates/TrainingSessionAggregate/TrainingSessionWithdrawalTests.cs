using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Behavior covered for a session whose training or trainer goes away: a session with participants
/// is delivered, unless nobody is left to deliver it (ADR 0118).
/// </summary>
public sealed class TrainingSessionWithdrawalTests
{
    private static readonly DateTimeOffset AfterEverything = Moments.Now.AddDays(60);

    /// <summary>A pre-0165 draft with history survives both manual and automatic removal attempts.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FinalWithdrawal_CancelsALegacyDraftWithHistory(bool trainerRemoved)
    {
        var (session, calendar) = LegacyDraftWithHistory();

        TrainingSessionPlanningDomainService.Discard(session, calendar)
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentHasBegun);
        session.Status.Should().Be(TrainingSessionStatus.Draft);
        session.DomainEvents.Should().BeEmpty();
        calendar.Commitments.Should().ContainSingle();

        var result = trainerRemoved
            ? TrainingSessionPlanningDomainService.WithdrawTrainer(session, calendar, TrainerWithdrawal.Final, Moments.Now)
            : TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Final, Moments.Now);

        result.ShouldBeSuccess();
        session.Status.Should().Be(TrainingSessionStatus.Canceled);
        session.Cancellation!.Cause.Should().Be(trainerRemoved ? CancellationCause.TrainerWithdrawn : CancellationCause.TrainingWithdrawn);
        session.DomainEvents.Should().ContainSingle();
        calendar.Commitments.Should().BeEmpty();
    }

    /// <summary>The system frees a past draft without announcing a cancellation after its end.</summary>
    [Fact]
    public void FinalWithdrawal_PreservesAnExpiredLegacyDraftWithoutCancelingIt()
    {
        var (session, calendar) = LegacyDraftWithHistory();

        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Final, AfterEverything)
            .ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Draft);
        session.DomainEvents.Should().BeEmpty();
        calendar.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// Withdraw training, final, discards a draft and frees its trainer.
    /// </summary>
    [Fact]
    public void WithdrawTraining_Final_DiscardsADraftAndFreesItsTrainer()
    {
        var (session, calendar) = Sessions.ReadyDraft();

        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Final, Moments.Now)
            .ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Discarded);
        calendar.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// Withdraw training, reversible, leaves a draft and its commitments as they were.
    /// </summary>
    [Fact]
    public void WithdrawTraining_Reversible_LeavesADraftAsItWas()
    {
        var (session, calendar) = Sessions.ReadyDraft();

        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Reversible, Moments.Now)
            .ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Draft);
        calendar.Commitments.Should().ContainSingle();
    }

    /// <summary>
    /// Withdraw training, either way, cancels a published session nobody enrolled in.
    /// </summary>
    /// <param name="withdrawal">The withdrawal's name.</param>
    [Theory]
    [InlineData("Final")]
    [InlineData("Reversible")]
    public void WithdrawTraining_EitherWay_CancelsAPublishedSessionNobodyEnrolledIn(string withdrawal)
    {
        var (session, calendar) = Sessions.Published();

        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, Withdrawal(withdrawal), Moments.Now)
            .ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Canceled);
        calendar.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// Withdraw training, either way, keeps a session with a participant and its trainer's
    /// commitment.
    /// </summary>
    /// <param name="withdrawal">The withdrawal's name.</param>
    [Theory]
    [InlineData("Final")]
    [InlineData("Reversible")]
    public void WithdrawTraining_EitherWay_KeepsASessionWithAParticipant(string withdrawal)
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, Withdrawal(withdrawal), Moments.Now)
            .ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published);
        session.KeptForItsParticipants.Should().BeTrue();
        calendar.Commitments.Should().ContainSingle();
    }

    /// <summary>
    /// A session kept for its participants, refuses a new one.
    /// </summary>
    [Fact]
    public void ASessionKeptForItsParticipants_RefusesANewOne()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Final, Moments.Now)
            .ShouldBeSuccess();

        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.SessionKeptForParticipants);

        session.Occupancy.Onsite.Should().Be(1);
    }

    /// <summary>
    /// A session kept for its participants, still lets one of them go.
    /// </summary>
    [Fact]
    public void ASessionKeptForItsParticipants_StillLetsOneOfThemGo()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Final, Moments.Now)
            .ShouldBeSuccess();

        session.ReleaseSeat(DeliveryChoice.Onsite, [], Moments.Now).ShouldBeSuccess();

        session.Occupancy.Should().Be(SeatOccupancy.Empty);
    }

    /// <summary>
    /// Withdraw training, a published session that is over, leaves it as it was.
    /// </summary>
    [Fact]
    public void WithdrawTraining_APublishedSessionThatIsOver_LeavesItAsItWas()
    {
        var (session, calendar) = Sessions.Published();

        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Final, AfterEverything)
            .ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>
    /// Withdraw training, a canceled session, leaves it as it was.
    /// </summary>
    [Fact]
    public void WithdrawTraining_ACanceledSession_LeavesItAsItWas()
    {
        var (session, calendar) = Sessions.Published();
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now)).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Final, Moments.Now)
            .ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Canceled);
        session.KeptForItsParticipants.Should().BeFalse();
    }

    /// <summary>
    /// Withdraw training, delivered twice, answers the second as it answered the first.
    /// </summary>
    /// <remarks>
    /// A fact is delivered at least once, so a session hears of the same withdrawal again.
    /// </remarks>
    [Fact]
    public void WithdrawTraining_DeliveredTwice_AnswersTheSecondAsItAnsweredTheFirst()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Final, Moments.Now)
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Final, Moments.Now)
            .ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published);
        session.KeptForItsParticipants.Should().BeTrue();
    }

    /// <summary>
    /// Withdraw trainer for good, discards a draft and frees the calendar.
    /// </summary>
    [Fact]
    public void WithdrawTrainerForGood_DiscardsADraftAndFreesTheCalendar()
    {
        var (session, calendar) = Sessions.ReadyDraft();

        TrainingSessionPlanningDomainService.WithdrawTrainer(session, calendar, TrainerWithdrawal.Final, Moments.Now).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Discarded);
        calendar.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// Withdraw trainer for good, cancels a session even with a participant, since nobody is left to
    /// deliver it.
    /// </summary>
    [Fact]
    public void WithdrawTrainerForGood_CancelsASessionEvenWithAParticipant()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        TrainingSessionPlanningDomainService.WithdrawTrainer(session, calendar, TrainerWithdrawal.Final, Moments.Now).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Canceled);
        calendar.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// Withdraw trainer for good, a published session that is over, leaves it as it was.
    /// </summary>
    [Fact]
    public void WithdrawTrainerForGood_APublishedSessionThatIsOver_LeavesItAsItWas()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        TrainingSessionPlanningDomainService.WithdrawTrainer(session, calendar, TrainerWithdrawal.Final, AfterEverything).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>
    /// A suspension, keeps a draft and the hours it holds, for the trainer to publish once
    /// reinstated.
    /// </summary>
    [Fact]
    public void ASuspension_KeepsADraftAndItsHours()
    {
        var (session, calendar) = Sessions.ReadyDraft();

        TrainingSessionPlanningDomainService.WithdrawTrainer(session, calendar, TrainerWithdrawal.Reversible, Moments.Now)
            .ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Draft);
        calendar.Commitments.Should().ContainSingle();
    }

    /// <summary>
    /// A suspension, cancels a published session even with a participant, and frees the calendar.
    /// </summary>
    [Fact]
    public void ASuspension_CancelsAPublishedSessionEvenWithAParticipant()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        TrainingSessionPlanningDomainService.WithdrawTrainer(session, calendar, TrainerWithdrawal.Reversible, Moments.Now)
            .ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Canceled);
        session.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(1, "the participant is owed a refund, so the seat stays on record");
        calendar.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// A suspension, cancels a session kept for its participants too: whoever keeps it, nobody is
    /// left to deliver it.
    /// </summary>
    [Fact]
    public void ASuspension_CancelsASessionKeptForItsParticipants()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Reversible, Moments.Now)
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.WithdrawTrainer(session, calendar, TrainerWithdrawal.Reversible, Moments.Now)
            .ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Canceled);
    }

    /// <summary>
    /// A suspension, leaves a session that is over as it was.
    /// </summary>
    [Fact]
    public void ASuspension_LeavesASessionThatIsOverAsItWas()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        TrainingSessionPlanningDomainService.WithdrawTrainer(session, calendar, TrainerWithdrawal.Reversible, AfterEverything)
            .ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>
    /// A second suspension, of a session the first already canceled, changes nothing.
    /// </summary>
    [Fact]
    public void ASecondSuspension_LeavesACanceledSessionCanceled()
    {
        var (session, calendar) = Sessions.Published();
        TrainingSessionPlanningDomainService.WithdrawTrainer(session, calendar, TrainerWithdrawal.Reversible, Moments.Now)
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.WithdrawTrainer(session, calendar, TrainerWithdrawal.Reversible, Moments.Now)
            .ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Canceled);
    }

    /// <summary>
    /// Either withdrawal, with a stranger's calendar, throws.
    /// </summary>
    [Fact]
    public void EitherWithdrawal_WithAStrangersCalendar_Throws()
    {
        var (session, _) = Sessions.Published();
        var (_, stranger) = Sessions.Draft();

        var training = () => TrainingSessionPlanningDomainService.WithdrawTraining(
            session, stranger, TrainingWithdrawal.Final, Moments.Now);
        var trainer = () => TrainingSessionPlanningDomainService.WithdrawTrainer(
            session, stranger, TrainerWithdrawal.Final, Moments.Now);

        training.Should().Throw<ArgumentException>().WithParameterName("trainerCalendar");
        trainer.Should().Throw<ArgumentException>().WithParameterName("trainerCalendar");
    }

    private static TrainingWithdrawal Withdrawal(string name)
        => name == "Final" ? TrainingWithdrawal.Final : TrainingWithdrawal.Reversible;

    private static PlannedSession LegacyDraftWithHistory()
    {
        var planned = Sessions.WithAnEnrollment();
        planned.Session.ReleaseSeat(DeliveryChoice.Onsite, [], Moments.Now).ShouldBeSuccess();
        // Recreate a persisted state that Unpublish no longer allows.
        typeof(TrainingSession).GetProperty(nameof(TrainingSession.Status))!.SetValue(planned.Session, TrainingSessionStatus.Draft);
        return planned;
    }
}
