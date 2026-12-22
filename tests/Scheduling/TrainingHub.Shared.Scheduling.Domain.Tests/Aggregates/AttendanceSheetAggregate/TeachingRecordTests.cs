using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.DomainEvents;
using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.AttendanceSheetAggregate;

/// <summary>Declarations and corrections retain the original delivery evidence.</summary>
public sealed class TeachingRecordTests
{
    private static readonly AttendanceCorrectionReason Reason =
        AttendanceCorrectionReason.Create("Minutes confirmed with both parties").ShouldBeSuccess();

    /// <summary>An interruption needs one declaration. An administrator can then correct the reviewed minutes.</summary>
    [Fact]
    public void OnlyTheTrainerCanMakeTheFirstInterruptionDeclaration()
    {
        var (session, calendar) = Sessions.Published();
        var day = session.Occurrences.Single();
        var at = day.FirstStart.AddMinutes(70);
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(at)).ShouldBeSuccess();
        var sheet = AttendanceSheet.Open(session, day.Id, [], at).ShouldBeSuccess();
        var original = sheet.Outcome;
        var trainer = Cancellations.Trainer;
        var administrator = UserId.Generate();

        sheet.CorrectTaughtMinutesByAdministrator(null, Evaluations.Minutes(50), Reason, administrator, at)
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidOutcome);
        TaughtMinutes.Create(-1).ShouldContainError(AttendanceSheetErrorCodes.InvalidTaughtMinutes);
        sheet.DeclareTaughtMinutes(Sessions.Published().Session, Evaluations.Minutes(10), trainer, at)
            .ShouldContainError(AttendanceSheetErrorCodes.UnknownOccurrence);
        sheet.Outcome.Should().BeSameAs(original);
        sheet.DomainEvents.Should().BeEmpty();

        sheet.DeclareTaughtMinutes(session, Evaluations.Minutes(55), trainer, at).ShouldBeSuccess();
        var declared = sheet.Outcome;
        sheet.DeclareTaughtMinutes(session, Evaluations.Minutes(60), trainer, at)
            .ShouldContainError(AttendanceSheetErrorCodes.TeachingAlreadyRecorded);
        sheet.CorrectTaughtMinutesByAdministrator(null, Evaluations.Minutes(60), Reason, administrator, at)
            .ShouldContainError(AttendanceSheetErrorCodes.TeachingRecordChanged);
        sheet.CorrectTaughtMinutesByAdministrator(Evaluations.Minutes(55), Evaluations.Minutes(55), Reason, administrator, at)
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrection);
        sheet.Outcome.Should().BeSameAs(declared);
        sheet.DomainEvents.Should().BeEmpty();

        sheet.CorrectTaughtMinutesByAdministrator(Evaluations.Minutes(55), Evaluations.Minutes(60), Reason, administrator, at.AddHours(1))
            .ShouldBeSuccess();
        sheet.Outcome!.TaughtMinutes.Should().Be(60);
        sheet.Outcome.Kind.Should().Be(OccurrenceOutcome.InterruptedName);
        sheet.Outcome.RecordedAt.Should().Be(at);
        sheet.Outcome.TeachingRecords.Should().Equal(
            TeachingRecord.Create(Evaluations.Minutes(55), trainer, at).ShouldBeSuccess(),
            TeachingRecord.Create(Evaluations.Minutes(60), administrator, at.AddHours(1), Reason).ShouldBeSuccess());
        declared!.TeachingRecords.Should().ContainSingle();
        original!.TeachingRecords.Should().BeEmpty();
    }

    /// <summary>A trainer or administrator cannot use this workflow to revise an explicit, uninterrupted outcome.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExplicitUninterruptedOutcomesRemainFinal(bool given)
    {
        var (session, _) = Sessions.Published();
        var day = session.Occurrences.Single();
        var end = day.Schedule.EndsAt;
        var sheet = AttendanceSheet.Open(session, day.Id, [], end).ShouldBeSuccess();
        var author = UserId.Generate();

        sheet.DeclareTaughtMinutes(session, Evaluations.Minutes(30), author, end).ShouldContainError(AttendanceSheetErrorCodes.NotInterrupted);
        sheet.Outcome.Should().BeNull();
        (given ? sheet.Close(end) : sheet.DeclareNotGiven(NotGivenCause.Other, null, end)).ShouldBeSuccess();
        var original = sheet.Outcome;
        sheet.DeclareTaughtMinutes(session, Evaluations.Minutes(30), author, end).ShouldContainError(AttendanceSheetErrorCodes.NotInterrupted);
        sheet.CorrectTaughtMinutesByAdministrator(null, Evaluations.Minutes(30), Reason, author, end)
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidOutcome);

        sheet.Outcome.Should().BeSameAs(original);
        sheet.DomainEvents.OfType<OccurrenceNotGivenDomainEvent>().Should().HaveCount(given ? 0 : 1);
    }

    /// <summary>A missed replacement does not erase the instruction before a move or add a second share.</summary>
    [Fact]
    public void AStartedOccurrenceMovedAndNeverMadeUp_KeepsTheEarlierInstruction()
    {
        var (session, calendar) = Sessions.Published();
        var day = session.Occurrences.Single();
        var author = Cancellations.Trainer;
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, day.Id,
            Moments.ScheduleIn(40), RescheduleReason.Unforeseen, author, day.FirstStart.AddMinutes(45)).ShouldBeSuccess();
        var end = day.Schedule.EndsAt;
        var sheet = AttendanceSheet.Open(session, day.Id, [], end).ShouldBeSuccess();
        var note = CancellationNote.Create("Private note").ShouldBeSuccess();
        sheet.DeclareNotGiven(NotGivenCause.Other, note, end).ShouldBeSuccess();

        sheet.DeclareTaughtMinutes(session, Evaluations.Minutes(30), author, end).ShouldBeSuccess();
        sheet.RemoveExpiredData(end.AddMonths(25)).ShouldBeSuccess();

        sheet.Outcome!.Kind.Should().Be(OccurrenceOutcome.NotGivenName);
        sheet.Outcome.Note.Should().BeNull();
        sheet.Outcome.TaughtMinutes.Should().Be(30);
        sheet.Outcome.TeachingRecords.Should().ContainSingle();
    }
}
