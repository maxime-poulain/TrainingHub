using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Behavior covered for why a <c>TrainingSession</c> was canceled: the causes a trainer may name,
/// the note, and the record every cancellation leaves, the trainer's and the system's alike.
/// </summary>
public sealed class TrainingSessionCancellationTests
{
    /// <summary>
    /// A trainer cancels for one of four causes.
    /// </summary>
    [Theory]
    [InlineData("TrainerUnavailable")]
    [InlineData("VenueUnavailable")]
    [InlineData("InsufficientDemand")]
    [InlineData("Other")]
    public void ChosenByTheTrainer_OneOfTheFourCauses_IsAccepted(string cause)
        => CancellationCause.ChosenByTheTrainer(cause).ShouldBeSuccess().Name.Should().Be(cause);

    /// <summary>
    /// A cause only the system records, or one nobody declared, is not the trainer's to name.
    /// </summary>
    [Theory]
    [InlineData("TrainingWithdrawn")]
    [InlineData("TrainerWithdrawn")]
    [InlineData("BelowMinimum")]
    [InlineData("trainerunavailable")]
    [InlineData("")]
    public void ChosenByTheTrainer_ASystemCauseOrAnUnknownOne_IsRefused(string cause)
        => CancellationCause.ChosenByTheTrainer(cause)
            .ShouldContainError(TrainingSessionErrorCodes.UnknownCancellationCause);

    /// <summary>
    /// A note is trimmed, says something, and stays within its length.
    /// </summary>
    [Fact]
    public void CancellationNote_IsTrimmed_AndRefusedBlankOrTooLong()
    {
        CancellationNote.Create("  Taken ill.  ").ShouldBeSuccess().Value.Should().Be("Taken ill.");
        CancellationNote.Create("   ").ShouldContainError(TrainingSessionErrorCodes.InvalidCancellationNote);
        CancellationNote.Create(new string('a', CancellationNote.MaximumLength)).ShouldBeSuccess();
        CancellationNote.Create(new string('a', CancellationNote.MaximumLength + 1))
            .ShouldContainError(TrainingSessionErrorCodes.InvalidCancellationNote);
    }

    /// <summary>
    /// The system records only the causes that are its own.
    /// </summary>
    [Fact]
    public void ByTheSystem_ACauseTheTrainerChooses_IsAProgrammingError()
    {
        var act = () => SessionCancellation.ByTheSystem(CancellationCause.Other, Moments.Now);

        act.Should().Throw<ArgumentException>();
    }

    /// <summary>
    /// A trainer's cancellation is kept on the session: the cause, the instant, the account and
    /// the note.
    /// </summary>
    [Fact]
    public void Cancel_ByTheTrainer_KeepsWhyWhenAndWho()
    {
        var (session, calendar) = Sessions.Published();
        var note = CancellationNote.Create("The room flooded.").ShouldBeSuccess();
        var cancellation = SessionCancellation.Create(
            CancellationCause.VenueUnavailable, Cancellations.Trainer, Moments.Now, note).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.Cancel(session, calendar, cancellation).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Canceled);
        session.Cancellation.Should().Be(cancellation);
        session.Cancellation!.CanceledBy.Should().Be(Cancellations.Trainer);
        session.Cancellation.Note!.Value.Should().Be("The room flooded.");
        calendar.Commitments.Should().BeEmpty("the session gave its hours back");
    }

    /// <summary>
    /// A trainer does not cancel for a cause only the system records.
    /// </summary>
    [Fact]
    public void Create_ACauseOfTheSystem_IsRefused() =>
        SessionCancellation.Create(CancellationCause.BelowMinimum, Cancellations.Trainer, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.UnknownCancellationCause);

    /// <summary>
    /// A cancellation the session refuses leaves no record behind.
    /// </summary>
    [Fact]
    public void Cancel_ADraft_IsRefused_AndRecordsNothing()
    {
        var (session, calendar) = Sessions.ReadyDraft();

        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now))
            .ShouldContainError(TrainingSessionErrorCodes.NotPublished);

        session.Cancellation.Should().BeNull();
    }

    /// <summary>
    /// The session is judged at the instant its cancellation records: once every occurrence is
    /// over, there is nothing left to cancel.
    /// </summary>
    [Fact]
    public void Cancel_RecordedOnceTheSessionIsOver_IsRefused()
    {
        var (session, calendar) = Sessions.Published();

        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now.AddDays(31)))
            .ShouldContainError(TrainingSessionErrorCodes.AlreadyOver);

        session.Cancellation.Should().BeNull();
    }

    /// <summary>
    /// A training withdrawn from a session nobody joined cancels it, and the session records that
    /// the system did, and why.
    /// </summary>
    [Fact]
    public void AWithdrawnTraining_RecordsItsCause()
    {
        var (session, calendar) = Sessions.Published();

        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Final, Moments.Now)
            .ShouldBeSuccess();

        ShouldBeCanceledByTheSystem(session, CancellationCause.TrainingWithdrawn);
    }

    /// <summary>
    /// A withdrawn trainer cancels their published sessions, and each records why.
    /// </summary>
    [Fact]
    public void AWithdrawnTrainer_RecordsItsCause()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        TrainingSessionPlanningDomainService.WithdrawTrainer(session, calendar, TrainerWithdrawal.Reversible, Moments.Now)
            .ShouldBeSuccess();

        ShouldBeCanceledByTheSystem(session, CancellationCause.TrainerWithdrawn);
    }

    /// <summary>
    /// A session below its minimum when its enrollment closes is canceled, and records why.
    /// </summary>
    [Fact]
    public void AMinimumNotReached_RecordsItsCause()
    {
        var (session, calendar) = Sessions.Published();

        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, Moments.Now.AddDays(21))
            .ShouldBeSuccess();

        ShouldBeCanceledByTheSystem(session, CancellationCause.BelowMinimum);
        session.Cancellation!.CanceledAt.Should().Be(Moments.Now.AddDays(21));
    }

    private static void ShouldBeCanceledByTheSystem(TrainingSession session, CancellationCause cause)
    {
        session.Status.Should().Be(TrainingSessionStatus.Canceled);
        session.Cancellation.Should().NotBeNull();
        session.Cancellation.Cause.Should().Be(cause);
        session.Cancellation.CanceledBy.Should().BeNull("nobody canceled it: the domain did");
        session.Cancellation.Note.Should().BeNull();
    }
}
