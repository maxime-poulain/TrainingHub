using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.Specifications;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>Expected attendance is not the same as a reserved seat (ADRs 0196 and 0199).</summary>
public sealed class EnrollmentHasDeclinedOrIsOnBreakForSpecificationTests
{
    private static readonly DateTimeOffset Asked = Moments.Now.AddDays(1);

    private readonly TrainingSession _session;
    private readonly TrainerCalendar _calendar;
    private readonly Enrollment _enrollment;
    private readonly TrainingOccurrence[] _days;

    /// <summary>One participant enrolled in a session of five weekly classes.</summary>
    public EnrollmentHasDeclinedOrIsOnBreakForSpecificationTests()
    {
        (_session, _calendar) = Sessions.PublishedWeekly();
        _enrollment = EnrollmentDomainService.EnrollAsync(_session, EnrollmentId.Generate(), UserId.Generate(), null,
                DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)
            .GetAwaiter().GetResult().ShouldBeSuccess();
        _days = [.. _session.Occurrences.OrderBy(day => day.Schedule.StartsAt)];
    }

    /// <summary>The participant is expected until a break is approved, including after a refusal or a retraction.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IsSatisfiedBy_AnUnapprovedBreak_DoesNotRemoveExpectedAttendance(bool retract)
    {
        var rule = RuleFor(1);
        rule.IsSatisfiedBy(_enrollment).Should().BeFalse();

        EnrollmentDomainService.RequestBreak(_session, _enrollment, [Shown(1)], Shown(2), Asked).ShouldBeSuccess();
        rule.IsSatisfiedBy(_enrollment).Should().BeFalse();

        if (retract)
        {
            EnrollmentDomainService.RetractBreak(_session, _enrollment, Asked).ShouldBeSuccess();
        }
        else
        {
            EnrollmentDomainService.DecideBreak(_session, _enrollment, _session.TrainerId, Asked, false, Asked).ShouldBeSuccess();
        }

        rule.IsSatisfiedBy(_enrollment).Should().BeFalse();
    }

    /// <summary>Approval removes attendance, not the seat. A return restores the classes yet to begin only.</summary>
    [Fact]
    public void IsSatisfiedBy_AnApprovedBreak_FollowsItsClassesAndAnEarlyReturn()
    {
        var firstMissed = RuleFor(1);
        var secondMissed = RuleFor(2);
        var returnClass = RuleFor(3);

        EnrollmentDomainService.RequestBreak(_session, _enrollment, [Shown(1), Shown(2)], Shown(3), Asked).ShouldBeSuccess();
        EnrollmentDomainService.DecideBreak(_session, _enrollment, _session.TrainerId, Asked, true, Asked).ShouldBeSuccess();

        firstMissed.IsSatisfiedBy(_enrollment).Should().BeTrue();
        secondMissed.IsSatisfiedBy(_enrollment).Should().BeTrue();
        returnClass.IsSatisfiedBy(_enrollment).Should().BeFalse();
        _days.Should().OnlyContain(day => day.Occupancy.Total == 1);

        EnrollmentDomainService.ReturnFromBreak(_session, _enrollment, _days[1].Schedule.StartsAt).ShouldBeSuccess();

        firstMissed.IsSatisfiedBy(_enrollment).Should().BeTrue();
        secondMissed.IsSatisfiedBy(_enrollment).Should().BeFalse();
        returnClass.IsSatisfiedBy(_enrollment).Should().BeFalse();
    }

    /// <summary>Declining removes the expectation of attendance and the seat for that occurrence alone.</summary>
    [Fact]
    public void IsSatisfiedBy_ADeclinedOccurrence_RemainsTrueWhenItMovesAgain()
    {
        var declined = RuleFor(1);
        var other = RuleFor(2);

        TrainingSessionPlanningDomainService.RescheduleOccurrence(_session, _calendar, _days[1].Id,
            Moments.ScheduleIn(60), RescheduleReason.Planned, UserId.Generate(), Moments.Now.AddMinutes(1)).ShouldBeSuccess();
        EnrollmentDomainService.DeclineOccurrence(_session, _enrollment, _days[1].Id, _days[1].Schedule.StartsAt, Asked)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(_session, _calendar, _days[1].Id,
            Moments.ScheduleIn(63), RescheduleReason.Planned, UserId.Generate(), Asked).ShouldBeSuccess();

        declined.IsSatisfiedBy(_enrollment).Should().BeTrue();
        other.IsSatisfiedBy(_enrollment).Should().BeFalse();
        _days[1].Occupancy.Total.Should().Be(0);
        _days[2].Occupancy.Total.Should().Be(1);
    }

    /// <summary>The occurrence-specific rule does not replace the enrollment status checked by each decision.</summary>
    [Fact]
    public void IsSatisfiedBy_AnEndedEnrollment_DoesNotReplaceTheStatusCheck()
    {
        var rule = RuleFor(0);
        EnrollmentDomainService.Withdraw(_session, _enrollment, Asked).ShouldBeSuccess();

        rule.IsSatisfiedBy(_enrollment).Should().BeFalse("the occurrence was neither declined nor missed on break");
        AttendanceSheet.Open(_session, _days[0].Id, [_enrollment], _days[0].Schedule.StartsAt).ShouldBeSuccess()
            .Entries.Should().BeEmpty();
        _enrollment.ChangeAbsence(_session, _days[0].Id, _enrollment.Participant, false, Asked)
            .ShouldContainError(EnrollmentErrorCodes.InvalidAbsence);
        Accommodations.Ask(_session, _enrollment, Asked).ShouldContainError(EnrollmentErrorCodes.NotActive);
    }

    /// <summary>Correcting an exclusion never restores an attendance row for a class already declined or missed on break.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RestoreParticipant_ADeclinedOrMissedClass_DoesNotManufactureAttendance(bool decline)
    {
        if (decline)
        {
            TrainingSessionPlanningDomainService.RescheduleOccurrence(_session, _calendar, _days[1].Id,
                Moments.ScheduleIn(60), RescheduleReason.Planned, UserId.Generate(), Moments.Now.AddMinutes(1)).ShouldBeSuccess();
            EnrollmentDomainService.DeclineOccurrence(_session, _enrollment, _days[1].Id, _days[1].Schedule.StartsAt, Asked)
                .ShouldBeSuccess();
        }
        else
        {
            EnrollmentDomainService.RequestBreak(_session, _enrollment, [Shown(1)], Shown(2), Asked).ShouldBeSuccess();
            EnrollmentDomainService.DecideBreak(_session, _enrollment, _session.TrainerId, Asked, true, Asked).ShouldBeSuccess();
        }

        var admin = UserId.Generate();
        var now = _days[1].FirstStart;
        var motive = ExclusionMotive.Create("Theft", "Explained at the meeting").ShouldBeSuccess();
        EnrollmentDomainService.Exclude(_session, _enrollment, admin, null, true, motive, now).ShouldBeSuccess();
        var sheet = AttendanceSheet.Open(_session, _days[1].Id, [_enrollment], now).ShouldBeSuccess();
        sheet.Entries.Should().BeEmpty();

        EnrollmentDomainService.Reinstate(_session, _enrollment, admin, true, now, Justifications.Of("Mistaken identity"))
            .ShouldBeSuccess();
        _enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        sheet.RestoreParticipant(_enrollment, now).ShouldBeSuccess();
        sheet.Entries.Should().BeEmpty();
    }

    private EnrollmentHasDeclinedOrIsOnBreakForSpecification RuleFor(int day) => new(_days[day].Id);

    private BreakOccurrence Shown(int day)
        => BreakOccurrence.Create(_days[day].Id, _days[day].Schedule.StartsAt).ShouldBeSuccess();
}
