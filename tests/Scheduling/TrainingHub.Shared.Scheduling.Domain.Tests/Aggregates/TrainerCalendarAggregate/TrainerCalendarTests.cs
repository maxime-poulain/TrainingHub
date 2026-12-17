using AwesomeAssertions;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainerCalendarAggregate;

/// <summary>
/// Behavior covered for <c>TrainerCalendar</c>.
/// </summary>
/// <remarks>
/// Every behavior of the calendar is internal and is reached through
/// <c>TrainingSessionPlanningDomainService</c> (ADR 0117), so these facts plan, move and release
/// occurrences of real sessions of one trainer, and read what the calendar holds afterwards.
/// </remarks>
public sealed class TrainerCalendarTests
{
    /// <summary>
    /// Open for, a trainer, is identified by Scheduling's trainer, not an account, and starts empty
    /// (ADR 0120).
    /// </summary>
    [Fact]
    public void OpenFor_ATrainer_IsIdentifiedByTheTrainerAndStartsEmpty()
    {
        var trainerId = TrainerId.Generate();

        var calendar = TrainerCalendar.OpenFor(trainerId);

        calendar.Id.Should().Be(trainerId);
        calendar.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// Planning an occurrence, a free slot, commits the trainer.
    /// </summary>
    [Fact]
    public void PlanningAnOccurrence_AFreeSlot_CommitsTheTrainer()
    {
        var (session, calendar) = Sessions.Draft();
        var occurrenceId = TrainingOccurrenceId.Generate();
        var schedule = Moments.ScheduleIn(days: 10);

        TrainingSessionPlanningDomainService.ScheduleOccurrence(session, calendar, occurrenceId, schedule, Moments.Now)
            .ShouldBeSuccess();

        var commitment = calendar.Commitments.Should().ContainSingle().Subject;
        commitment.TrainingSessionId.Should().Be(session.Id);
        commitment.TrainingOccurrenceId.Should().Be(occurrenceId);
        commitment.Schedule.Should().Be(schedule);
    }

    /// <summary>
    /// Planning an occurrence, a slot overlapping an occurrence of another session, is refused.
    /// </summary>
    [Fact]
    public void PlanningAnOccurrence_ASlotOverlappingAnOccurrenceOfAnotherSession_IsRefused()
    {
        var (first, calendar) = Sessions.Draft();
        var (second, _) = Sessions.DraftFor(calendar);
        Plan(first, calendar, Moments.ScheduleIn(days: 10)).ShouldBeSuccess();

        Plan(second, calendar, Moments.ScheduleIn(days: 10, hours: 2))
            .ShouldContainError(TrainerCalendarErrorCodes.Overlap);

        calendar.Commitments.Should().ContainSingle();
    }

    /// <summary>
    /// Planning an occurrence, a slot starting as another session's ends, is accepted.
    /// </summary>
    [Fact]
    public void PlanningAnOccurrence_ASlotStartingAsAnotherSessionsEnds_IsAccepted()
    {
        var (first, calendar) = Sessions.Draft();
        var (second, _) = Sessions.DraftFor(calendar);
        Plan(first, calendar, Moments.ScheduleIn(days: 10)).ShouldBeSuccess();

        Plan(second, calendar, Moments.ScheduleIn(days: 10, hours: 3)).ShouldBeSuccess();

        calendar.Commitments.Should().HaveCount(2);
    }

    /// <summary>
    /// Planning an occurrence, an identifier another session already committed the trainer to, is
    /// refused.
    /// </summary>
    /// <remarks>
    /// The session cannot see it — the occurrence is another session's — so the calendar is what
    /// refuses a second commitment under the same identifier.
    /// </remarks>
    [Fact]
    public void PlanningAnOccurrence_AnIdentifierAnotherSessionAlreadyCommittedTheTrainerTo_IsRefused()
    {
        var (first, calendar) = Sessions.Draft();
        var (second, _) = Sessions.DraftFor(calendar);
        var occurrenceId = TrainingOccurrenceId.Generate();
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                first, calendar, occurrenceId, Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                second, calendar, occurrenceId, Moments.ScheduleIn(days: 20), Moments.Now)
            .ShouldContainError(TrainerCalendarErrorCodes.AlreadyReserved);

        second.Occurrences.Should().BeEmpty();
    }

    /// <summary>
    /// Moving an occurrence, a free slot, moves the commitment and frees the previous slot.
    /// </summary>
    [Fact]
    public void MovingAnOccurrence_AFreeSlot_MovesTheCommitmentAndFreesThePreviousSlot()
    {
        var (session, calendar) = Sessions.Draft();
        var (other, _) = Sessions.DraftFor(calendar);
        var occurrenceId = TrainingOccurrenceId.Generate();
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                session, calendar, occurrenceId, Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, occurrenceId, Moments.ScheduleIn(days: 12), Moments.Now)
            .ShouldBeSuccess();

        calendar.Commitments.Should().ContainSingle().Which.Schedule.Should().Be(Moments.ScheduleIn(days: 12));
        Plan(other, calendar, Moments.ScheduleIn(days: 10)).ShouldBeSuccess();
    }

    /// <summary>
    /// Moving an occurrence, a slot taken by another session, is refused and the trainer stays
    /// committed where they were.
    /// </summary>
    [Fact]
    public void MovingAnOccurrence_ASlotTakenByAnotherSession_IsRefusedAndTheTrainerStaysCommittedWhereTheyWere()
    {
        var (session, calendar) = Sessions.Draft();
        var (other, _) = Sessions.DraftFor(calendar);
        var occurrenceId = TrainingOccurrenceId.Generate();
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                session, calendar, occurrenceId, Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldBeSuccess();
        Plan(other, calendar, Moments.ScheduleIn(days: 12)).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, occurrenceId, Moments.ScheduleIn(days: 12, hours: 1), Moments.Now)
            .ShouldContainError(TrainerCalendarErrorCodes.Overlap);

        calendar.Commitments.Should().Contain(commitment =>
            commitment.TrainingOccurrenceId == occurrenceId && commitment.Schedule == Moments.ScheduleIn(days: 10));
    }

    /// <summary>
    /// Moving an occurrence, whose commitment was forgotten once it ended, takes the new slot.
    /// </summary>
    /// <remarks>
    /// A draft keeps an occurrence whose day has passed until somebody moves it, while the
    /// calendar forgot it at its next write. The move is the session's to allow, and the calendar
    /// takes the new slot rather than refusing for a commitment it was right to forget.
    /// </remarks>
    [Fact]
    public void MovingAnOccurrence_WhoseCommitmentWasForgottenOnceItEnded_TakesTheNewSlot()
    {
        var (session, calendar) = Sessions.Draft();
        var (other, _) = Sessions.DraftFor(calendar);
        var occurrenceId = TrainingOccurrenceId.Generate();
        var later = Moments.Now.AddDays(2);
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                session, calendar, occurrenceId, Moments.ScheduleIn(days: 1), Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                other, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 20), later)
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, occurrenceId, Moments.ScheduleIn(days: 10), later)
            .ShouldBeSuccess();

        calendar.Commitments.Should().Contain(commitment =>
            commitment.TrainingOccurrenceId == occurrenceId && commitment.Schedule == Moments.ScheduleIn(days: 10));
    }

    /// <summary>
    /// Removing an occurrence, frees the slot.
    /// </summary>
    [Fact]
    public void RemovingAnOccurrence_FreesTheSlot()
    {
        var (session, calendar) = Sessions.Draft();
        var occurrenceId = TrainingOccurrenceId.Generate();
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                session, calendar, occurrenceId, Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.RemoveOccurrence(session, calendar, occurrenceId).ShouldBeSuccess();

        calendar.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// Removing an occurrence, whose commitment was forgotten once it ended, is accepted.
    /// </summary>
    [Fact]
    public void RemovingAnOccurrence_WhoseCommitmentWasForgottenOnceItEnded_IsAccepted()
    {
        var (session, calendar) = Sessions.Draft();
        var (other, _) = Sessions.DraftFor(calendar);
        var occurrenceId = TrainingOccurrenceId.Generate();
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                session, calendar, occurrenceId, Moments.ScheduleIn(days: 1), Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                other, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 20), Moments.Now.AddDays(2))
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.RemoveOccurrence(session, calendar, occurrenceId).ShouldBeSuccess();

        session.Occurrences.Should().BeEmpty();
        calendar.Commitments.Should().ContainSingle();
    }

    /// <summary>
    /// Discarding a draft, frees every occurrence of that session and no other.
    /// </summary>
    [Fact]
    public void DiscardingADraft_FreesEveryOccurrenceOfThatSessionAndNoOther()
    {
        var (session, calendar) = Sessions.Draft();
        var (other, _) = Sessions.DraftFor(calendar);
        Plan(session, calendar, Moments.ScheduleIn(days: 10)).ShouldBeSuccess();
        Plan(session, calendar, Moments.ScheduleIn(days: 11)).ShouldBeSuccess();
        Plan(other, calendar, Moments.ScheduleIn(days: 12)).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.Discard(session, calendar).ShouldBeSuccess();

        calendar.Commitments.Should().ContainSingle().Which.TrainingSessionId.Should().Be(other.Id);
    }

    /// <summary>
    /// A write, drops the commitments that have ended and keeps the one under way.
    /// </summary>
    [Fact]
    public void AWrite_DropsTheCommitmentsThatHaveEndedAndKeepsTheOneUnderWay()
    {
        var (session, calendar) = Sessions.Draft();
        var ended = TrainingOccurrenceId.Generate();
        var underWay = TrainingOccurrenceId.Generate();
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                session, calendar, ended, Moments.ScheduleIn(days: 1), Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                session, calendar, underWay, Moments.ScheduleIn(days: 2), Moments.Now)
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 10),
                Moments.Now.AddDays(2).AddHours(1))
            .ShouldBeSuccess();

        calendar.Commitments.Select(commitment => commitment.TrainingOccurrenceId)
            .Should().HaveCount(2).And.Contain(underWay).And.NotContain(ended);
    }

    private static Result Plan(TrainingSession session, TrainerCalendar calendar, OccurrenceSchedule schedule)
        => TrainingSessionPlanningDomainService.ScheduleOccurrence(
            session, calendar, TrainingOccurrenceId.Generate(), schedule, Moments.Now);
}
