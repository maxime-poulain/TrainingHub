using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Behavior covered for rescheduling an occurrence of a <c>TrainingSession</c>.
/// </summary>
/// <remarks>
/// The occurrence of every session here starts thirty days after the present instant of the
/// tests and lasts three hours, so each test moves the clock rather than the occurrence.
/// </remarks>
public sealed class TrainingSessionRescheduleTests
{
    private static readonly UserId Trainer = UserId.Generate();
    private static readonly DateTimeOffset Start = Moments.Now.AddDays(30);

    /// <summary>
    /// A planned reschedule, forty-eight hours ahead to the minute, moves the occurrence and keeps the trace.
    /// </summary>
    [Fact]
    public void APlannedReschedule_FortyEightHoursAheadToTheMinute_MovesTheOccurrenceAndKeepsTheTrace()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        var occurrenceId = session.OnlyOccurrenceId();
        var previous = session.Occurrences.Single().Schedule;
        var next = Moments.ScheduleIn(days: 37);
        var recordedAt = Start.AddHours(-48);
        var note = RescheduleNote.Create("The room is being renovated that week.").ShouldBeSuccess();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar, occurrenceId, next, RescheduleReason.Planned, Trainer, recordedAt, note)
            .ShouldBeSuccess();

        var occurrence = session.Occurrences.Single();
        occurrence.Schedule.Should().Be(next);
        var trace = occurrence.Reschedules.Should().ContainSingle().Subject;
        trace.PreviousSchedule.Should().Be(previous);
        trace.NewSchedule.Should().Be(next);
        trace.Reason.Should().Be(RescheduleReason.Planned);
        trace.RescheduledBy.Should().Be(Trainer);
        trace.RescheduledAt.Should().Be(recordedAt);
        trace.Note.Should().Be(note);
    }

    /// <summary>
    /// A planned reschedule, less than forty-eight hours ahead, is refused.
    /// </summary>
    [Fact]
    public void APlannedReschedule_LessThanFortyEightHoursAhead_IsRefused()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar,
                session.OnlyOccurrenceId(), Moments.ScheduleIn(days: 37), RescheduleReason.Planned, Trainer,
                Start.AddHours(-48).AddMinutes(1))
            .ShouldContainError(TrainingSessionErrorCodes.RescheduleNoticeTooShort);

        session.Occurrences.Single().Reschedules.Should().BeEmpty();
    }

    /// <summary>
    /// An unforeseen reschedule, the morning of the occurrence, owes no notice.
    /// </summary>
    [Fact]
    public void AnUnforeseenReschedule_TheMorningOfTheOccurrence_OwesNoNotice()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar,
                session.OnlyOccurrenceId(), Moments.ScheduleIn(days: 37), RescheduleReason.Unforeseen, Trainer,
                Start.AddHours(-1))
            .ShouldBeSuccess();

        session.Occurrences.Single().Reschedules.Single().Reason.Should().Be(RescheduleReason.Unforeseen);
    }

    /// <summary>
    /// An unforeseen reschedule, while the occurrence is under way, is still accepted.
    /// </summary>
    [Fact]
    public void AnUnforeseenReschedule_WhileTheOccurrenceIsUnderWay_IsStillAccepted()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar,
                session.OnlyOccurrenceId(), Moments.ScheduleIn(days: 37), RescheduleReason.Unforeseen, Trainer,
                Start.AddHours(1))
            .ShouldBeSuccess();
    }

    /// <summary>
    /// A reschedule, once the occurrence was due to end, is refused whatever its reason.
    /// </summary>
    [Fact]
    public void AReschedule_OnceTheOccurrenceWasDueToEnd_IsRefusedWhateverItsReason()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar,
                session.OnlyOccurrenceId(), Moments.ScheduleIn(days: 37), RescheduleReason.Unforeseen, Trainer,
                Start.AddHours(3))
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceAlreadyOver);
    }

    /// <summary>
    /// A reschedule, keeps the enrollments, the trainer and the status.
    /// </summary>
    /// <remarks>
    /// Rescheduling an occurrence is not canceling a training: nobody is unenrolled and nobody
    /// else delivers it.
    /// </remarks>
    [Fact]
    public void AReschedule_KeepsTheEnrollmentsTheTrainerAndTheStatus()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        var trainerId = session.TrainerId;

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar,
                session.OnlyOccurrenceId(), Moments.ScheduleIn(days: 37), RescheduleReason.Unforeseen, Trainer,
                Start.AddHours(-1))
            .ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published);
        session.TrainerId.Should().Be(trainerId);
        session.Occupancy.TakenFor(DeliveryChoice.Onsite).Should().Be(1);
    }

    /// <summary>
    /// A reschedule, to the schedule the occurrence already has, is refused and leaves no trace.
    /// </summary>
    [Fact]
    public void AReschedule_ToTheScheduleTheOccurrenceAlreadyHas_IsRefusedAndLeavesNoTrace()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar,
                session.OnlyOccurrenceId(), Moments.ScheduleIn(days: 30), RescheduleReason.Planned, Trainer, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.RescheduleMovesNothing);

        session.Occurrences.Single().Reschedules.Should().BeEmpty();
    }

    /// <summary>
    /// A reschedule, a new schedule of another duration, is refused.
    /// </summary>
    [Fact]
    public void AReschedule_ANewScheduleOfAnotherDuration_IsRefused()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        var start = Moments.Now.AddDays(37);
        var shorter = OccurrenceSchedule.Create(start, start.AddHours(2)).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar, session.OnlyOccurrenceId(), shorter, RescheduleReason.Planned, Trainer, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.RescheduleChangesDuration);
    }

    /// <summary>
    /// A reschedule, a new schedule that is not in the future, is refused.
    /// </summary>
    [Fact]
    public void AReschedule_ANewScheduleThatIsNotInTheFuture_IsRefused()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar,
                session.OnlyOccurrenceId(), Moments.ScheduleIn(days: 25), RescheduleReason.Unforeseen, Trainer,
                Start.AddHours(-1))
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceInThePast);
    }

    /// <summary>
    /// A reschedule, a new schedule overlapping another occurrence, is refused.
    /// </summary>
    [Fact]
    public void AReschedule_ANewScheduleOverlappingAnotherOccurrence_IsRefused()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        var first = session.OnlyOccurrenceId();
        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 37), Moments.Now)
            .ShouldBeSuccess();
        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar,
                first, Moments.ScheduleIn(days: 37, hours: 1), RescheduleReason.Planned, Trainer, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.OccurrencesOverlap);
    }

    /// <summary>
    /// A reschedule, a new schedule before enrollment closes, is refused.
    /// </summary>
    [Fact]
    public void AReschedule_ANewScheduleBeforeEnrollmentCloses_IsRefused()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar,
                session.OnlyOccurrenceId(), Moments.ScheduleIn(days: 15), RescheduleReason.Planned, Trainer, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentClosesAfterFirstOccurrence);
    }

    /// <summary>
    /// A reschedule, a draft or an unknown occurrence, is refused.
    /// </summary>
    [Fact]
    public void AReschedule_ADraftOrAnUnknownOccurrence_IsRefused()
    {
        var (draft, draftCalendar) = Sessions.ReadyDraft();
        var (published, publishedCalendar) = Sessions.Published();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                draft, draftCalendar,
                draft.OnlyOccurrenceId(), Moments.ScheduleIn(days: 37), RescheduleReason.Planned, Trainer, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.NotPublished);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                published, publishedCalendar,
                TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 37), RescheduleReason.Planned, Trainer, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.UnknownOccurrence);
    }

    /// <summary>
    /// Two reschedules, are kept oldest first.
    /// </summary>
    [Fact]
    public void TwoReschedules_AreKeptOldestFirst()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        var occurrenceId = session.OnlyOccurrenceId();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar, occurrenceId, Moments.ScheduleIn(days: 37), RescheduleReason.Planned, Trainer, Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar,
                occurrenceId, Moments.ScheduleIn(days: 44), RescheduleReason.Unforeseen, Trainer, Moments.Now.AddDays(36))
            .ShouldBeSuccess();

        session.Occurrences.Single().Reschedules.Select(reschedule => reschedule.Reason)
            .Should().Equal(RescheduleReason.Planned, RescheduleReason.Unforeseen);
        session.Occurrences.Single().Schedule.Should().Be(Moments.ScheduleIn(days: 44));
    }

    /// <summary>
    /// A reason is read by its exact name, Planned or Unforeseen, and nothing else.
    /// </summary>
    [Fact]
    public void RescheduleReason_IsReadByItsExactName()
    {
        RescheduleReason.Create("Planned").ShouldBeSuccess().Should().Be(RescheduleReason.Planned);
        RescheduleReason.Create("Unforeseen").ShouldBeSuccess().Should().Be(RescheduleReason.Unforeseen);
        RescheduleReason.Create("planned").ShouldContainError(TrainingSessionErrorCodes.UnknownRescheduleReason);
        RescheduleReason.Create("Illness").ShouldContainError(TrainingSessionErrorCodes.UnknownRescheduleReason);
    }
}
