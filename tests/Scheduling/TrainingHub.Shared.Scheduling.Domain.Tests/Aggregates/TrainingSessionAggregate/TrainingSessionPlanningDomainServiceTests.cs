using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Behavior covered for <c>TrainingSessionPlanningDomainService</c>: a session and its trainer's
/// calendar change as one, or neither changes (ADR 0117).
/// </summary>
public sealed class TrainingSessionPlanningDomainServiceTests
{
    /// <summary>
    /// Schedule occurrence, refused by the calendar, leaves the session as it was.
    /// </summary>
    [Fact]
    public void ScheduleOccurrence_RefusedByTheCalendar_LeavesTheSessionAsItWas()
    {
        var (other, calendar) = Sessions.Draft();
        var (session, _) = Sessions.DraftFor(calendar);
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                other, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 10, hours: 1), Moments.Now)
            .ShouldContainError(TrainerCalendarErrorCodes.Overlap);

        session.Occurrences.Should().BeEmpty();
    }

    /// <summary>
    /// Schedule occurrence, refused by the session, names the session's rule and leaves the
    /// calendar as it was.
    /// </summary>
    /// <remarks>
    /// The new occurrence overlaps one of its own session, so the calendar would refuse it too;
    /// the session is asked first, and its rule is the one a trainer can act on.
    /// </remarks>
    [Fact]
    public void ScheduleOccurrence_RefusedByTheSession_NamesTheSessionsRuleAndLeavesTheCalendarAsItWas()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        var commitments = calendar.Commitments.ToList();

        var errors = TrainingSessionPlanningDomainService.ScheduleOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 30, hours: 1), Moments.Now)
            .ShouldBeFailure();

        errors.Select(error => error.ErrorCode).Should().Equal(TrainingSessionErrorCodes.OccurrencesOverlap);
        calendar.Commitments.Should().Equal(commitments);
    }

    /// <summary>
    /// Change occurrence schedule, refused by the calendar, leaves the occurrence where it was.
    /// </summary>
    [Fact]
    public void ChangeOccurrenceSchedule_RefusedByTheCalendar_LeavesTheOccurrenceWhereItWas()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        var (other, _) = Sessions.DraftFor(calendar);
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                other, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 35), Moments.Now)
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, session.OnlyOccurrenceId(), Moments.ScheduleIn(days: 35, hours: 1), Moments.Now)
            .ShouldContainError(TrainerCalendarErrorCodes.Overlap);

        session.Occurrences.Single().Schedule.Should().Be(Moments.ScheduleIn(days: 30));
    }

    /// <summary>
    /// Reschedule occurrence, accepted, moves the trainer's commitment with the occurrence.
    /// </summary>
    [Fact]
    public void RescheduleOccurrence_Accepted_MovesTheTrainersCommitmentWithTheOccurrence()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        var occurrenceId = session.OnlyOccurrenceId();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar, occurrenceId, Moments.ScheduleIn(days: 37), RescheduleReason.Planned,
                UserId.Generate(), Moments.Now)
            .ShouldBeSuccess();

        calendar.Commitments.Should().ContainSingle().Which.Schedule.Should().Be(Moments.ScheduleIn(days: 37));
    }

    /// <summary>
    /// Reschedule occurrence, refused by the calendar, leaves no trace and the occurrence where it
    /// was.
    /// </summary>
    [Fact]
    public void RescheduleOccurrence_RefusedByTheCalendar_LeavesNoTraceAndTheOccurrenceWhereItWas()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        var (other, _) = Sessions.DraftFor(calendar);
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                other, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 37), Moments.Now)
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar, session.OnlyOccurrenceId(), Moments.ScheduleIn(days: 37), RescheduleReason.Planned,
                UserId.Generate(), Moments.Now)
            .ShouldContainError(TrainerCalendarErrorCodes.Overlap);

        var occurrence = session.Occurrences.Single();
        occurrence.Schedule.Should().Be(Moments.ScheduleIn(days: 30));
        occurrence.Reschedules.Should().BeEmpty();
    }

    /// <summary>
    /// Cancel, a published session, frees the trainer of every occurrence it held.
    /// </summary>
    [Fact]
    public void Cancel_APublishedSession_FreesTheTrainerOfEveryOccurrenceItHeld()
    {
        var (session, calendar) = Sessions.Published();
        var (other, _) = Sessions.DraftFor(calendar);
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                other, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 40), Moments.Now)
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now)).ShouldBeSuccess();

        calendar.Commitments.Should().ContainSingle().Which.TrainingSessionId.Should().Be(other.Id);
    }

    /// <summary>
    /// Cancel, a session whose every occurrence is over, is refused.
    /// </summary>
    /// <remarks>
    /// It was delivered or it was not, and neither is a cancellation — the reason an occurrence
    /// that is over is never rescheduled either.
    /// </remarks>
    [Fact]
    public void Cancel_ASessionWhoseEveryOccurrenceIsOver_IsRefused()
    {
        var (session, calendar) = Sessions.Published();

        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now.AddDays(31)))
            .ShouldContainError(TrainingSessionErrorCodes.AlreadyOver);

        session.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>
    /// Cancel, a session still under way, is accepted.
    /// </summary>
    /// <remarks>
    /// The first occurrence is over and the second is ahead: what remains will not take place.
    /// </remarks>
    [Fact]
    public void Cancel_ASessionStillUnderWay_IsAccepted()
    {
        var (session, calendar) = Sessions.Published();
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 31), Moments.Now)
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now.AddDays(30).AddHours(4)))
            .ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Canceled);
    }

    /// <summary>
    /// Discard, a draft, is accepted.
    /// </summary>
    [Fact]
    public void Discard_ADraft_IsAccepted()
    {
        var (session, calendar) = Sessions.ReadyDraft();

        TrainingSessionPlanningDomainService.Discard(session, calendar).ShouldBeSuccess();

        calendar.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// Discard, a published or a canceled session, is refused and keeps the trainer committed.
    /// </summary>
    /// <remarks>
    /// Somebody was told those sessions would take place: a published one is canceled, and a
    /// canceled one is kept.
    /// </remarks>
    [Fact]
    public void Discard_APublishedOrACanceledSession_IsRefusedAndKeepsTheTrainerCommitted()
    {
        var (published, publishedCalendar) = Sessions.Published();
        var (canceled, canceledCalendar) = Sessions.Published();
        TrainingSessionPlanningDomainService.Cancel(canceled, canceledCalendar, Cancellations.ByTheTrainer(Moments.Now)).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.Discard(published, publishedCalendar)
            .ShouldContainError(TrainingSessionErrorCodes.NotDraft);
        TrainingSessionPlanningDomainService.Discard(canceled, canceledCalendar)
            .ShouldContainError(TrainingSessionErrorCodes.NotDraft);

        publishedCalendar.Commitments.Should().ContainSingle();
    }

    /// <summary>
    /// Every operation, given the calendar of another trainer, throws.
    /// </summary>
    /// <remarks>
    /// A defect of the caller rather than a business refusal: a session commits its own trainer
    /// and nobody else.
    /// </remarks>
    [Fact]
    public void EveryOperation_GivenTheCalendarOfAnotherTrainer_Throws()
    {
        var (session, _) = Sessions.ReadyDraft();
        var stranger = TrainerCalendar.OpenFor(TrainerId.Generate());
        var occurrenceId = session.OnlyOccurrenceId();

        Action[] operations =
        [
            () => TrainingSessionPlanningDomainService.ScheduleOccurrence(
                session, stranger, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 40), Moments.Now),
            () => TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, stranger, occurrenceId, Moments.ScheduleIn(days: 40), Moments.Now),
            () => TrainingSessionPlanningDomainService.RemoveOccurrence(session, stranger, occurrenceId),
            () => TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, stranger, occurrenceId, Moments.ScheduleIn(days: 40), RescheduleReason.Planned,
                UserId.Generate(), Moments.Now),
            () => TrainingSessionPlanningDomainService.Cancel(session, stranger, Cancellations.ByTheTrainer(Moments.Now)),
            () => TrainingSessionPlanningDomainService.Discard(session, stranger),
        ];

        foreach (var operation in operations)
        {
            operation.Should().Throw<ArgumentException>().WithParameterName("trainerCalendar");
        }

        session.Occurrences.Should().ContainSingle();
        stranger.Commitments.Should().BeEmpty();
    }
}
