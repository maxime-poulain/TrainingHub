using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainerCalendarAggregate;

/// <summary>
/// Behavior covered for <c>TrainerCalendar</c>.
/// </summary>
public sealed class TrainerCalendarTests
{
    private static readonly TrainingSessionId Session = TrainingSessionId.Generate();

    /// <summary>
    /// Open for, a trainer, is identified by the trainer's account and starts empty.
    /// </summary>
    [Fact]
    public void OpenFor_ATrainer_IsIdentifiedByTheTrainersAccountAndStartsEmpty()
    {
        var trainerId = UserId.Generate();

        var calendar = TrainerCalendar.OpenFor(trainerId);

        calendar.Id.Should().Be(trainerId);
        calendar.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// Reserve, a free slot, commits the trainer.
    /// </summary>
    [Fact]
    public void Reserve_AFreeSlot_CommitsTheTrainer()
    {
        var calendar = TrainerCalendar.OpenFor(UserId.Generate());
        var occurrenceId = TrainingOccurrenceId.Generate();
        var schedule = Moments.ScheduleIn(days: 10);

        calendar.Reserve(Session, occurrenceId, schedule, Moments.Now).ShouldBeSuccess();

        var commitment = calendar.Commitments.Should().ContainSingle().Subject;
        commitment.TrainingSessionId.Should().Be(Session);
        commitment.TrainingOccurrenceId.Should().Be(occurrenceId);
        commitment.Schedule.Should().Be(schedule);
    }

    /// <summary>
    /// Reserve, a slot overlapping an occurrence of another session, is refused.
    /// </summary>
    [Fact]
    public void Reserve_ASlotOverlappingAnOccurrenceOfAnotherSession_IsRefused()
    {
        var calendar = TrainerCalendar.OpenFor(UserId.Generate());
        calendar.Reserve(Session, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldBeSuccess();

        calendar.Reserve(
                TrainingSessionId.Generate(), TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 10, hours: 2),
                Moments.Now)
            .ShouldContainError(TrainerCalendarErrorCodes.Overlap);

        calendar.Commitments.Should().ContainSingle();
    }

    /// <summary>
    /// Reserve, a slot starting as another ends, is accepted.
    /// </summary>
    [Fact]
    public void Reserve_ASlotStartingAsAnotherEnds_IsAccepted()
    {
        var calendar = TrainerCalendar.OpenFor(UserId.Generate());
        calendar.Reserve(Session, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldBeSuccess();

        calendar.Reserve(Session, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 10, hours: 3), Moments.Now)
            .ShouldBeSuccess();

        calendar.Commitments.Should().HaveCount(2);
    }

    /// <summary>
    /// Reserve, an occurrence already in the calendar, is refused.
    /// </summary>
    [Fact]
    public void Reserve_AnOccurrenceAlreadyInTheCalendar_IsRefused()
    {
        var calendar = TrainerCalendar.OpenFor(UserId.Generate());
        var occurrenceId = TrainingOccurrenceId.Generate();
        calendar.Reserve(Session, occurrenceId, Moments.ScheduleIn(days: 10), Moments.Now).ShouldBeSuccess();

        calendar.Reserve(Session, occurrenceId, Moments.ScheduleIn(days: 20), Moments.Now)
            .ShouldContainError(TrainerCalendarErrorCodes.AlreadyReserved);
    }

    /// <summary>
    /// Move, a free slot, moves the commitment and frees the previous slot.
    /// </summary>
    [Fact]
    public void Move_AFreeSlot_MovesTheCommitmentAndFreesThePreviousSlot()
    {
        var calendar = TrainerCalendar.OpenFor(UserId.Generate());
        var occurrenceId = TrainingOccurrenceId.Generate();
        calendar.Reserve(Session, occurrenceId, Moments.ScheduleIn(days: 10), Moments.Now).ShouldBeSuccess();

        calendar.Move(occurrenceId, Moments.ScheduleIn(days: 12), Moments.Now).ShouldBeSuccess();

        calendar.Commitments.Should().ContainSingle().Which.Schedule.Should().Be(Moments.ScheduleIn(days: 12));
        calendar.Reserve(Session, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldBeSuccess();
    }

    /// <summary>
    /// Move, a slot overlapping its own previous one, is accepted.
    /// </summary>
    [Fact]
    public void Move_ASlotOverlappingItsOwnPreviousOne_IsAccepted()
    {
        var calendar = TrainerCalendar.OpenFor(UserId.Generate());
        var occurrenceId = TrainingOccurrenceId.Generate();
        calendar.Reserve(Session, occurrenceId, Moments.ScheduleIn(days: 10), Moments.Now).ShouldBeSuccess();

        calendar.Move(occurrenceId, Moments.ScheduleIn(days: 10, hours: 1), Moments.Now).ShouldBeSuccess();
    }

    /// <summary>
    /// Move, a slot taken by another commitment, is refused and the trainer stays committed where they were.
    /// </summary>
    [Fact]
    public void Move_ASlotTakenByAnotherCommitment_IsRefusedAndTheTrainerStaysCommittedWhereTheyWere()
    {
        var calendar = TrainerCalendar.OpenFor(UserId.Generate());
        var occurrenceId = TrainingOccurrenceId.Generate();
        calendar.Reserve(Session, occurrenceId, Moments.ScheduleIn(days: 10), Moments.Now).ShouldBeSuccess();
        calendar.Reserve(Session, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 12), Moments.Now)
            .ShouldBeSuccess();

        calendar.Move(occurrenceId, Moments.ScheduleIn(days: 12, hours: 1), Moments.Now)
            .ShouldContainError(TrainerCalendarErrorCodes.Overlap);

        calendar.Commitments.Should().Contain(commitment =>
            commitment.TrainingOccurrenceId == occurrenceId && commitment.Schedule == Moments.ScheduleIn(days: 10));
    }

    /// <summary>
    /// Move and release, an occurrence the calendar does not hold, is refused.
    /// </summary>
    [Fact]
    public void MoveAndRelease_AnOccurrenceTheCalendarDoesNotHold_IsRefused()
    {
        var calendar = TrainerCalendar.OpenFor(UserId.Generate());
        var unknown = TrainingOccurrenceId.Generate();

        calendar.Move(unknown, Moments.ScheduleIn(days: 12), Moments.Now)
            .ShouldContainError(TrainerCalendarErrorCodes.UnknownCommitment);
        calendar.Release(unknown)
            .ShouldContainError(TrainerCalendarErrorCodes.UnknownCommitment);
    }

    /// <summary>
    /// Release, a commitment, frees the slot.
    /// </summary>
    [Fact]
    public void Release_ACommitment_FreesTheSlot()
    {
        var calendar = TrainerCalendar.OpenFor(UserId.Generate());
        var occurrenceId = TrainingOccurrenceId.Generate();
        calendar.Reserve(Session, occurrenceId, Moments.ScheduleIn(days: 10), Moments.Now).ShouldBeSuccess();

        calendar.Release(occurrenceId).ShouldBeSuccess();

        calendar.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// Release session, frees every occurrence of that session and no other.
    /// </summary>
    [Fact]
    public void ReleaseSession_FreesEveryOccurrenceOfThatSessionAndNoOther()
    {
        var calendar = TrainerCalendar.OpenFor(UserId.Generate());
        var other = TrainingSessionId.Generate();
        calendar.Reserve(Session, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 10), Moments.Now).ShouldBeSuccess();
        calendar.Reserve(Session, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 11), Moments.Now).ShouldBeSuccess();
        calendar.Reserve(other, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 12), Moments.Now).ShouldBeSuccess();

        calendar.ReleaseSession(Session);

        calendar.Commitments.Should().ContainSingle().Which.TrainingSessionId.Should().Be(other);
    }

    /// <summary>
    /// A write, drops the commitments that have ended and keeps the one under way.
    /// </summary>
    [Fact]
    public void AWrite_DropsTheCommitmentsThatHaveEndedAndKeepsTheOneUnderWay()
    {
        var calendar = TrainerCalendar.OpenFor(UserId.Generate());
        var ended = TrainingOccurrenceId.Generate();
        var underWay = TrainingOccurrenceId.Generate();
        calendar.Reserve(Session, ended, Moments.ScheduleIn(days: 1), Moments.Now).ShouldBeSuccess();
        calendar.Reserve(Session, underWay, Moments.ScheduleIn(days: 2), Moments.Now).ShouldBeSuccess();

        calendar.Reserve(Session, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 10), Moments.Now.AddDays(2).AddHours(1))
            .ShouldBeSuccess();

        calendar.Commitments.Select(commitment => commitment.TrainingOccurrenceId)
            .Should().HaveCount(2).And.Contain(underWay).And.NotContain(ended);
    }
}
