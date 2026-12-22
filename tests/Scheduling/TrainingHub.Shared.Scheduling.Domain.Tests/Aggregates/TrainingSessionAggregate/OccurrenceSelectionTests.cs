using AwesomeAssertions;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>One decision covers every confirmed occurrence and its trainer's commitment.</summary>
public sealed class OccurrenceSelectionTests
{
    /// <summary>Adjacent occurrences keep distinct identities and can be changed independently.</summary>
    [Fact]
    public void AdjacentOccurrences_CanBeEditedIndependently()
    {
        var (session, calendar) = Sessions.Draft();
        TrainingSessionPlanningDomainService.AddOccurrences(session, calendar,
            [In(30), In(30, 3)], Moments.Now).ShouldBeSuccess();

        session.Occurrences.Select(item => item.Id).Should().HaveCount(2).And.OnlyHaveUniqueItems();
        calendar.Commitments.Select(item => item.TrainingOccurrenceId)
            .Should().BeEquivalentTo(session.Occurrences.Select(item => item.Id));
        TrainingSessionPlanningDomainService.RemoveOccurrence(session, calendar, session.Occurrences.First().Id, Moments.Now)
            .ShouldBeSuccess();
        calendar.Commitments.Single().TrainingOccurrenceId.Should().Be(session.OnlyOccurrenceId());
    }

    /// <summary>All offending rows are identified. Even an expired commitment survives a refusal.</summary>
    [Fact]
    public void AConflictOnTheLastDate_LeavesBothAggregatesUntouched()
    {
        var (other, calendar) = Sessions.ReadyDraft();
        var (session, _) = Sessions.DraftFor(calendar);
        TrainingSessionPlanningDomainService.PlanOccurrence(other, calendar, TrainingOccurrenceId.Generate(),
            Moments.ScheduleIn(1), Moments.Now).ShouldBeSuccess();
        var before = calendar.Commitments.ToArray();
        var invalidTimeResult = OccurrenceSchedule.CreateInBrusselsTime(new DateOnly(2027, 3, 28), new TimeOnly(2, 0), new TimeOnly(3, 0));

        var result = TrainingSessionPlanningDomainService.AddOccurrences(session, calendar,
            [In(3), invalidTimeResult, In(5), In(5, 1), In(6), In(30)], Moments.Now.AddDays(2));

        result.ShouldBeFailure().Select(error => (error.ItemIndex, error.ErrorCode)).Should().BeEquivalentTo(
            [(1, TrainingSessionErrorCodes.LocalTimeDoesNotExist),
             (2, TrainingSessionErrorCodes.OccurrencesOverlap),
             (3, TrainingSessionErrorCodes.OccurrencesOverlap),
             (4, TrainingSessionErrorCodes.OccurrenceDayUnavailable),
             (5, TrainerCalendarErrorCodes.Overlap)]);
        session.Occurrences.Should().BeEmpty();
        calendar.Commitments.Should().Equal(before);
        session.DomainEvents.Should().BeEmpty();
        calendar.DomainEvents.Should().BeEmpty();
    }

    /// <summary>Even a pair of raw instants cannot occupy a single tick on the following local date.</summary>
    [Fact]
    public void Saturday_CanEndAtMidnightButNotOneTickLater()
    {
        var (session, calendar) = Sessions.Draft();
        var midnight = new DateTimeOffset(2027, 3, 27, 23, 0, 0, TimeSpan.Zero);
        var start = midnight.AddHours(-3);
        var tooLate = OccurrenceSchedule.Create(start, midnight.AddTicks(1)).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.PlanOccurrence(session, calendar, TrainingOccurrenceId.Generate(), tooLate, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceEndsAfterMidnight);
        calendar.Commitments.Should().BeEmpty();
        session.Occurrences.Should().BeEmpty();

        TrainingSessionPlanningDomainService.PlanOccurrence(session, calendar, TrainingOccurrenceId.Generate(),
            OccurrenceSchedule.Create(start, midnight).ShouldBeSuccess(), Moments.Now).ShouldBeSuccess();
        calendar.Commitments.Single().Schedule.EndsAt.Should().Be(midnight);
    }

    /// <summary>Each change checks the Brussels start date, including an explicit reschedule.</summary>
    [Theory]
    [InlineData(27)]
    [InlineData(28)]
    public void SundaysAndHolidays_RefuseSingleAndMovedOccurrences(int days)
    {
        var (session, calendar) = Sessions.Published();
        session.ClearDomainEvents();
        var id = session.OnlyOccurrenceId();
        var invalid = Moments.ScheduleIn(days);
        TrainingSessionPlanningDomainService.PlanOccurrence(session, calendar, TrainingOccurrenceId.Generate(), invalid, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceDayUnavailable);
        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(session, calendar, id, invalid, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceDayUnavailable);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, id, invalid, RescheduleReason.Planned,
            UserId.Generate(), Moments.Now).ShouldContainError(TrainingSessionErrorCodes.OccurrenceDayUnavailable);

        session.Occurrences.Single().Schedule.Should().Be(Moments.ScheduleIn(30));
        calendar.Commitments.Single().Schedule.Should().Be(Moments.ScheduleIn(30));
        session.DomainEvents.Should().BeEmpty();
        calendar.DomainEvents.Should().BeEmpty();
    }

    /// <summary>Enrollment between preview and confirmation freezes the entire schedule.</summary>
    [Fact]
    public void TheFirstSeat_PreventsConfirmation()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        session.ClearDomainEvents();
        TrainingSessionPlanningDomainService.AddOccurrences(session, calendar, [In(31), In(32)], Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.ScheduleFrozen);

        session.Occurrences.Should().ContainSingle();
        calendar.Commitments.Should().ContainSingle();
        session.DomainEvents.Should().BeEmpty();
        calendar.DomainEvents.Should().BeEmpty();
    }

    private static Result<OccurrenceSchedule> In(int days, int hours = 0)
        => Result<OccurrenceSchedule>.Success(Moments.ScheduleIn(days, hours));
}
