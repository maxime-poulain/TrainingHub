using AwesomeAssertions;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>A definite postponement differs from a search in which teaching at the old time is still possible.</summary>
public sealed class UndatedPostponementTests
{
    private readonly UserId _owner = UserId.Generate();
    private readonly TrainerCalendar _candidate = TrainerCalendar.OpenFor(TrainerId.Generate());

    /// <summary>AC-NOT-24. Tell participants when the venue closure is known, once, and free the trainer.</summary>
    [Fact]
    public void PostponeWithoutDate_AnnouncesOnceAndLetsThePrincipalSetANewDayAfterTheOriginalStart()
    {
        var (session, initial) = Sessions.Published();
        var day = session.Occurrences.Single();
        var original = day.Schedule;
        var monday = original.StartsAt.AddDays(-2);

        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, initial, day.Id, monday).ShouldBeSuccess();
        day.NeedsReplacement.Should().BeTrue();
        day.PostponedAt.Should().Be(monday);
        initial.Commitments.Should().BeEmpty();
        session.Replacements.Should().BeEmpty();
        session.DomainEvents.OfType<TrainerReplacementChangedDomainEvent>().Should().ContainSingle()
            .Which.FirstSlot.Should().Be(original);

        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, initial, day.Id, monday.AddHours(1)).ShouldBeSuccess();
        session.ExpireReplacements(original.StartsAt).ShouldBeSuccess();
        day.PostponedAt.Should().Be(monday);
        session.DomainEvents.OfType<TrainerReplacementChangedDomainEvent>().Should()
            .ContainSingle(item => item.Outcome == ReplacementOutcome.Postponed && item.TrainingOccurrenceId == day.Id);
        AttendanceSheet.Open(session, day.Id, [], original.StartsAt).ShouldBeFailure();

        var next = Moments.ScheduleIn(31);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, initial, day.Id, next,
            RescheduleReason.Unforeseen, _owner, original.EndsAt).ShouldBeSuccess();

        day.Schedule.Should().Be(next);
        day.FirstStart.Should().Be(next.StartsAt);
        day.InterruptedStart.Should().BeNull();
        day.Reschedules.Single().PostponedAt.Should().Be(monday);
        day.PostponedAt.Should().BeNull();
        day.NeedsReplacement.Should().BeFalse();
        initial.Commitments.Single().Schedule.Should().Be(next);
        session.DomainEvents.OfType<TrainingOccurrenceRescheduledDomainEvent>().Should().ContainSingle();
        AttendanceSheet.Open(session, day.Id, [], next.StartsAt).ShouldBeSuccess().TrainerId.Should().Be(initial.Id);
    }

    /// <summary>The wrong calendar and a class already in progress cannot be silently released.</summary>
    [Fact]
    public void PostponeWithoutDate_WrongCalendarOrReachedStart_LeavesTheClassIntact()
    {
        var (session, initial) = Sessions.Published();
        var day = session.Occurrences.Single();

        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, _candidate, day.Id, Moments.Now)
            .ShouldBeRefusedWith(TrainingSessionErrorCodes.InvalidReplacement, "This class is taught by somebody else.");
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, initial, day.Id, day.Schedule.StartsAt)
            .ShouldBeRefusedWith(TrainingSessionErrorCodes.InvalidReplacement, "This class has begun. It can no longer be postponed.");

        initial.Commitments.Should().ContainSingle();
        day.NeedsReplacement.Should().BeFalse();
        day.PostponedAt.Should().BeNull();
        session.DomainEvents.OfType<TrainerReplacementChangedDomainEvent>().Should().BeEmpty();
    }

    /// <summary>An invitation is indivisible. Postponing one class never transfers the remaining classes.</summary>
    [Fact]
    public void PostponeWithoutDate_ExpiresTheWholeInvitationButOnlyPostponesTheChosenDay()
    {
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(item => item.Schedule.StartsAt).ToArray();
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _owner,
            [days[0].Id, days[1].Id], Moments.Now).ShouldBeSuccess();
        var invitation = session.Replacements.Single();

        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, initial, days[0].Id, Moments.Now).ShouldBeSuccess();

        invitation.Outcome.Should().Be("Expired");
        TrainingSessionPlanningDomainService.AnswerReplacement(session, _candidate, invitation.Id, true, true,
            new Dictionary<TrainerId, TrainerCalendar> { [initial.Id] = initial }, Moments.Now, UserId.Generate())
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        _candidate.Commitments.Should().BeEmpty();
        initial.Commitments.Single().TrainingOccurrenceId.Should().Be(days[1].Id);
        days[1].PostponedAt.Should().BeNull();
        days[1].NeedsReplacement.Should().BeTrue();
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _owner, [days[1].Id], Moments.Now)
            .ShouldBeSuccess();
    }

    /// <summary>An earlier substitute may agree again, but only on a different schedule.</summary>
    [Fact]
    public void PostponeWithoutDate_ReleasesTheSubstituteAndRequiresFreshConsentForTheNewDay()
    {
        var (session, initial) = Sessions.Published();
        var day = session.Occurrences.Single();
        var original = day.Schedule;
        var previous = new Dictionary<TrainerId, TrainerCalendar> { [initial.Id] = initial };
        var user = UserId.Generate();
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _owner, [day.Id], Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, _candidate, session.Replacements.Single().Id,
            true, true, previous, Moments.Now, user).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, _candidate, day.Id, Moments.Now).ShouldBeSuccess();

        _candidate.Commitments.Should().BeEmpty();
        day.ReplacementTrainerId.Should().BeNull();
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _owner, [day.Id], Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.InvalidReplacement);
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _owner, [day.Id], Moments.Now, original)
            .ShouldContainError(TrainingSessionErrorCodes.InvalidReplacement);
        var next = Moments.ScheduleIn(31);
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _owner, [day.Id], Moments.Now, next)
            .ShouldBeSuccess();
        var invitation = session.Replacements.Last();
        invitation.ExpiresAt.Should().Be(next.StartsAt);
        session.ExpireReplacements(original.StartsAt).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, _candidate, invitation.Id,
            true, true, previous, original.EndsAt, user).ShouldBeSuccess();

        day.Schedule.Should().Be(next);
        day.InterruptedStart.Should().BeNull();
        day.Reschedules.Single().PostponedAt.Should().Be(Moments.Now);
        day.ReplacementTrainerId.Should().Be(_candidate.Id);
        _candidate.Commitments.Single().Schedule.Should().Be(next);
        session.DomainEvents.OfType<TrainerReplacementChangedDomainEvent>().Should()
            .ContainSingle(item => item.Outcome == ReplacementOutcome.Postponed);
    }

    /// <summary>A failed move preserves the invitation. A successful move by the principal supersedes it.</summary>
    [Fact]
    public void Rebooking_CommitsTheCalendarBeforeEndingAnOutstandingInvitation()
    {
        var (session, initial) = Sessions.Published();
        var day = session.Occurrences.Single();
        var busy = Moments.ScheduleIn(31);
        var other = Sessions.DraftFor(initial);
        TrainingSessionPlanningDomainService.PlanOccurrence(other.Session, initial, TrainingOccurrenceId.Generate(),
            busy, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, initial, day.Id, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _owner, [day.Id], Moments.Now, busy)
            .ShouldBeSuccess();
        var invitation = session.Replacements.Single();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, initial, day.Id, busy,
            RescheduleReason.Unforeseen, _owner, Moments.Now).ShouldContainError(TrainerCalendarErrorCodes.Overlap);
        invitation.Outcome.Should().Be(TrainerReplacement.Pending);
        day.PostponedAt.Should().Be(Moments.Now);
        day.Reschedules.Should().BeEmpty();
        session.DomainEvents.OfType<TrainingOccurrenceRescheduledDomainEvent>().Should().BeEmpty();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, initial, day.Id, Moments.ScheduleIn(32),
            RescheduleReason.Unforeseen, _owner, Moments.Now).ShouldBeSuccess();
        invitation.Outcome.Should().Be("Expired");
        day.NeedsReplacement.Should().BeFalse();
        initial.Commitments.Should().HaveCount(2);
    }

    /// <summary>
    /// ENR-52. A former slot is no appointment: it is neither the day the session begins nor the
    /// end of anything, and a new date brings the occurrence back among the scheduled ones.
    /// </summary>
    [Fact]
    public void PostponeWithoutDate_TakesTheFormerSlotOutOfWhatIsScheduled_UntilANewDateIsSet()
    {
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(item => item.Schedule.StartsAt).ToArray();
        var first = days[0].Schedule;
        var second = days[1].Schedule;
        session.FirstScheduledStart.Should().Be(first.StartsAt);
        session.LastScheduledEnd.Should().Be(second.EndsAt);

        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, initial, days[1].Id, Moments.Now).ShouldBeSuccess();

        days[1].AwaitsNewDate.Should().BeTrue();
        days[0].AwaitsNewDate.Should().BeFalse();
        session.FirstScheduledStart.Should().Be(first.StartsAt);
        session.LastScheduledEnd.Should().Be(first.EndsAt);

        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, initial, days[0].Id, Moments.Now).ShouldBeSuccess();

        session.FirstScheduledStart.Should().BeNull();
        session.LastScheduledEnd.Should().BeNull();
        days[0].Schedule.Should().Be(first, "the former slot stays readable as a reference");

        var next = Moments.ScheduleIn(40);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, initial, days[0].Id, next,
            RescheduleReason.Unforeseen, _owner, Moments.Now).ShouldBeSuccess();

        days[0].AwaitsNewDate.Should().BeFalse();
        session.FirstScheduledStart.Should().Be(next.StartsAt);
        session.LastScheduledEnd.Should().Be(next.EndsAt);
    }

    /// <summary>
    /// ENR-52. A search for cover keeps its date: the occurrence stays an appointment until its
    /// start passes without cover, and the missed start is then recorded as a postponement.
    /// </summary>
    [Fact]
    public void ASearchForCover_KeepsTheOccurrenceScheduled_UntilItsStartPassesWithoutCover()
    {
        var (session, _) = Sessions.Published();
        var day = session.Occurrences.Single();
        var slot = day.Schedule;
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _owner, [day.Id], Moments.Now)
            .ShouldBeSuccess();

        day.NeedsReplacement.Should().BeTrue();
        day.AwaitsNewDate.Should().BeFalse();
        session.FirstScheduledStart.Should().Be(slot.StartsAt);
        session.LastScheduledEnd.Should().Be(slot.EndsAt);

        session.ExpireReplacements(slot.StartsAt.AddTicks(-1)).ShouldBeSuccess();
        day.AwaitsNewDate.Should().BeFalse();

        session.ExpireReplacements(slot.StartsAt).ShouldBeSuccess();
        day.AwaitsNewDate.Should().BeTrue();
        session.FirstScheduledStart.Should().BeNull();
        session.LastScheduledEnd.Should().BeNull();
    }
}
