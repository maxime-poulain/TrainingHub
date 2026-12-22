using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>A declaration and an administrative decision cannot prove or disprove attendance.</summary>
public sealed class AbsenceReportTests
{
    /// <summary>A participant who anticipated missing a class can still attend it.</summary>
    [Fact]
    public async Task ADeclarationNeverChangesTheSeatOrPreventsPresent()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session);
        var day = session.Occurrences.MinBy(item => item.FirstStart)!;
        var seats = day.Occupancy;
        enrollment.ClearDomainEvents();
        enrollment.ChangeAbsence(session, day.Id, enrollment.Participant, true, Moments.Now).ShouldBeSuccess();
        enrollment.ReviewAbsence(session, day.Id, UserId.Generate(), Moments.Now, true, day.FirstStart).ShouldBeSuccess();

        var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], day.FirstStart).ShouldBeSuccess();
        sheet.Entries.Single().Mark.Should().Be(AttendanceMark.NotRecorded);
        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, UserId.Generate(), day.FirstStart).ShouldBeSuccess();

        sheet.Entries.Single().Mark.Should().Be(AttendanceMark.Present);
        enrollment.AbsenceReports.Should().ContainSingle().Which.Status.Should().Be("Accepted");
        day.Occupancy.Should().Be(seats);
        enrollment.SeatChanges.Should().BeEmpty();
        enrollment.DomainEvents.Should().BeEmpty();
    }

    /// <summary>Refuse a stranger, decline duplicate reports, freeze the current report at the start.</summary>
    [Fact]
    public async Task OnlyTheParticipantCanDeclareAndRetractBeforeTheStart()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session);
        var day = session.Occurrences.MinBy(item => item.FirstStart)!;
        var before = day.FirstStart.AddTicks(-1);
        enrollment.ClearDomainEvents();

        enrollment.ChangeAbsence(session, day.Id, UserId.Generate(), true, before)
            .ShouldContainError(EnrollmentErrorCodes.InvalidAbsence);
        enrollment.ChangeAbsence(session, day.Id, enrollment.Participant, false, before).ShouldBeSuccess();
        enrollment.AbsenceReports.Single().Status.Should().Be("Reported");
        enrollment.ReviewAbsence(session, day.Id, UserId.Generate(), before, false, day.FirstStart)
            .ShouldContainError(EnrollmentErrorCodes.InvalidAbsence);
        enrollment.ChangeAbsence(session, day.Id, enrollment.Participant, true, before)
            .ShouldContainError(EnrollmentErrorCodes.InvalidAbsence);
        enrollment.ChangeAbsence(session, day.Id, enrollment.Participant, null, before).ShouldBeSuccess();
        enrollment.ChangeAbsence(session, day.Id, enrollment.Participant, false, day.FirstStart)
            .ShouldContainError(EnrollmentErrorCodes.InvalidAbsence);
        enrollment.AbsenceReports.Should().BeEmpty();
        enrollment.DomainEvents.Should().BeEmpty();
    }

    /// <summary>A retracted report cannot be decided through an old browser tab.</summary>
    [Theory]
    [InlineData(true, "Accepted")]
    [InlineData(false, "Rejected")]
    public async Task OnlyAPendingReportCanBeReviewedBeforeTheDeadline(bool accepted, string status)
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session);
        var day = session.Occurrences.MinBy(item => item.FirstStart)!;
        var reviewer = UserId.Generate();
        var reportedAt = Moments.Now.AddMinutes(1);
        var close = day.Schedule.EndsAt.AddDays(7);
        enrollment.ChangeAbsence(session, day.Id, enrollment.Participant, true, Moments.Now).ShouldBeSuccess();
        enrollment.ChangeAbsence(session, day.Id, enrollment.Participant, null, Moments.Now).ShouldBeSuccess();
        enrollment.ChangeAbsence(session, day.Id, enrollment.Participant, true, reportedAt).ShouldBeSuccess();

        enrollment.ReviewAbsence(session, day.Id, reviewer, Moments.Now, accepted, reportedAt)
            .ShouldContainError(EnrollmentErrorCodes.InvalidAbsence);
        enrollment.ChangeAbsence(session, day.Id, enrollment.Participant, null, day.FirstStart)
            .ShouldContainError(EnrollmentErrorCodes.InvalidAbsence);
        enrollment.ReviewAbsence(session, day.Id, reviewer, reportedAt, accepted, close)
            .ShouldContainError(EnrollmentErrorCodes.InvalidAbsence);
        enrollment.AbsenceReports.Single().Status.Should().Be("Pending");
        enrollment.ReviewAbsence(session, day.Id, reviewer, reportedAt, accepted, close.AddTicks(-1)).ShouldBeSuccess();
        enrollment.ReviewAbsence(session, day.Id, reviewer, reportedAt, !accepted, close.AddTicks(-1))
            .ShouldContainError(EnrollmentErrorCodes.InvalidAbsence);

        var decision = enrollment.AbsenceReports.Single();
        decision.Status.Should().Be(status);
        decision.ReviewedBy.Should().Be(reviewer);
        decision.ReviewedAt.Should().Be(close.AddTicks(-1));
        enrollment.UnlinkExpiredParticipant(day.Schedule.EndsAt, close.AddYears(3)).ShouldBeSuccess();
        enrollment.AbsenceReports.Should().BeEmpty();
    }

    /// <summary>An undated occurrence is frozen, and the same declaration follows its new date.</summary>
    [Fact]
    public async Task AnAbsenceFollowsTheOccurrenceToItsNewDate()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session);
        var day = session.Occurrences.MinBy(item => item.FirstStart)!;
        var formerStart = day.FirstStart;
        enrollment.ChangeAbsence(session, day.Id, enrollment.Participant, true, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, day.Id, formerStart.AddDays(-2))
            .ShouldBeSuccess();
        enrollment.ChangeAbsence(session, day.Id, enrollment.Participant, null, formerStart.AddDays(-1))
            .ShouldContainError(EnrollmentErrorCodes.InvalidAbsence);
        enrollment.ReviewAbsence(session, day.Id, UserId.Generate(), Moments.Now, true, formerStart)
            .ShouldContainError(EnrollmentErrorCodes.InvalidAbsence);

        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, day.Id, Moments.ScheduleIn(32),
            RescheduleReason.Unforeseen, UserId.Generate(), formerStart).ShouldBeSuccess();

        enrollment.AbsenceReports.Single().TrainingOccurrenceId.Should().Be(day.Id);
        enrollment.ChangeAbsence(session, day.Id, enrollment.Participant, null, formerStart.AddHours(1)).ShouldBeSuccess();
        enrollment.AbsenceReports.Should().BeEmpty();
    }

    private static async Task<Enrollment> EnrollAsync(TrainingSession session)
        => (await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), UserId.Generate(), null,
            DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
}
