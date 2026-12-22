using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>One occurrence called off for good while the session goes on (CAN-07, ADR 0194).</summary>
public sealed class OccurrenceCancellationTests
{
    /// <summary>The occurrence leaves the schedule and its trainer's calendar, and stays on record.</summary>
    [Fact]
    public void CancelOccurrence_AmongOthers_ReleasesItAloneAndKeepsWhatItWas()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (first, second) = Days(session);
        var slot = first.Schedule;
        var revision = session.FirstScheduleId;

        Cancel(session, calendar, first).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published);
        session.Occurrences.Should().Equal(second);
        calendar.Commitments.Should().ContainSingle().Which.TrainingOccurrenceId.Should().Be(second.Id);
        var canceled = session.CanceledOccurrences.Should().ContainSingle().Which;
        canceled.TrainingOccurrenceId.Should().Be(first.Id);
        canceled.Schedule.Should().Be(slot);
        canceled.Cancellation.Should().Be(Cancellations.ByTheTrainer(Moments.Now));
        canceled.PostponedAt.Should().BeNull();
        canceled.Reschedules.Should().BeEmpty();
        session.FirstScheduleId.Should().NotBe(revision, "the session now begins on another day");
        session.DomainEvents.OfType<TrainingOccurrenceCanceledDomainEvent>().Should().ContainSingle().Which.Should().Be(
            new TrainingOccurrenceCanceledDomainEvent(session.Id, session.TrainingId, first.Id, session.TrainerId,
                session.TrainerId, canceled.Cancellation.Cause, slot));
    }

    /// <summary>The class that has begun was taught, if only in part, so its evidence stays.</summary>
    [Fact]
    public void CancelOccurrence_FromItsStart_IsRefusedWithoutAnyChange()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (first, _) = Days(session);

        Cancel(session, calendar, first, first.FirstStart).ShouldContainError(TrainingSessionErrorCodes.OccurrenceBegun);

        Unchanged(session, calendar);
        Cancel(session, calendar, first, first.FirstStart.AddTicks(-1)).ShouldBeSuccess();
    }

    /// <summary>A class moved while under way already gave part of its teaching.</summary>
    [Fact]
    public void CancelOccurrence_InterruptedThenMoved_IsRefused()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (first, _) = Days(session);
        var during = first.FirstStart.AddMinutes(10);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, first.Id, Moments.ScheduleIn(40),
            RescheduleReason.Unforeseen, UserId.Generate(), during).ShouldBeSuccess();

        Cancel(session, calendar, first, during).ShouldContainError(TrainingSessionErrorCodes.OccurrenceBegun);

        session.CanceledOccurrences.Should().BeEmpty();
    }

    /// <summary>The former slot of a postponed class was never taught, however long ago it was.</summary>
    [Fact]
    public void CancelOccurrence_AwaitingANewDate_IsAllowedPastItsFormerSlotAndRemembersThePostponement()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (first, _) = Days(session);
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, first.Id, Moments.Now).ShouldBeSuccess();

        Cancel(session, calendar, first, first.Schedule.EndsAt.AddDays(3)).ShouldBeSuccess();

        session.CanceledOccurrences.Single().PostponedAt.Should().Be(Moments.Now);
    }

    /// <summary>With nothing else taught or to teach, the whole session ends instead.</summary>
    [Fact]
    public void CancelOccurrence_TheLastOne_IsRefused()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (first, second) = Days(session);

        Cancel(session, calendar, second, second.FirstStart.AddHours(-1), first.Id)
            .ShouldContainError(TrainingSessionErrorCodes.LastOccurrence);
        Unchanged(session, calendar);
        Cancel(session, calendar, second, second.FirstStart.AddHours(-1)).ShouldBeSuccess();
        Cancel(session, calendar, first).ShouldContainError(TrainingSessionErrorCodes.LastOccurrence);
    }

    /// <summary>A draft has nobody to tell, and an occurrence already called off is no longer there.</summary>
    [Fact]
    public void CancelOccurrence_OutsideAPublishedSessionOrTwice_IsRefused()
    {
        var draft = Sessions.ReadyDraft();
        Cancel(draft.Session, draft.Calendar, draft.Session.Occurrences.Single())
            .ShouldContainError(TrainingSessionErrorCodes.NotPublished);

        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (first, _) = Days(session);
        Cancel(session, calendar, first).ShouldBeSuccess();
        Cancel(session, calendar, first).ShouldContainError(TrainingSessionErrorCodes.UnknownOccurrence);
        session.CanceledOccurrences.Should().ContainSingle();
    }

    /// <summary>What the system decides ends the whole session, so one occurrence always has an author.</summary>
    [Fact]
    public void CancelOccurrence_WithoutAnAuthor_IsRefused()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();

        TrainingSessionPlanningDomainService.CancelOccurrence(session, calendar, Days(session).First.Id,
                SessionCancellation.ByTheSystem(CancellationCause.BelowMinimum, Moments.Now), [])
            .ShouldContainError(TrainingSessionErrorCodes.UnknownCancellationCause);

        Unchanged(session, calendar);
    }

    /// <summary>The colleague who took the class over is the one it frees, and nobody else's calendar will do.</summary>
    [Fact]
    public void CancelOccurrence_TaughtByAColleague_FreesTheColleague()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (first, second) = Days(session);
        var colleague = TrainerCalendar.OpenFor(TrainerId.Generate());
        TrainingSessionPlanningDomainService.ProposeReplacement(
            session, colleague, UserId.Generate(), [first.Id], Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, colleague, session.Replacements.Single().Id, true, true,
            new Dictionary<TrainerId, TrainerCalendar> { [calendar.Id] = calendar }, Moments.Now, UserId.Generate()).ShouldBeSuccess();

        var stranger = () => Cancel(session, calendar, first);
        stranger.Should().Throw<ArgumentException>();
        Cancel(session, colleague, first).ShouldBeSuccess();

        colleague.Commitments.Should().BeEmpty();
        calendar.Commitments.Should().ContainSingle().Which.TrainingOccurrenceId.Should().Be(second.Id);
        session.DomainEvents.OfType<TrainingOccurrenceCanceledDomainEvent>().Single().AssignedTrainerId.Should().Be(colleague.Id);
    }

    /// <summary>
    /// FIN-25. The class called off counts in full and as not delivered, for whoever had enrolled
    /// before, and is nobody else's loss.
    /// </summary>
    [Fact]
    public void ACanceledOccurrence_IsOwedAtTheEndToWhoeverItWasPromisedTo()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (first, second) = Days(session);
        Cancel(session, calendar, second).ShouldBeSuccess();
        var given = OccurrenceOutcome.Given(first.Schedule.EndsAt);

        DueTo(Moments.Now).Should().Be(272.25m, "half of 544.50 was never delivered");
        DueTo(Moments.Now.AddTicks(1)).Should().BeNull("the price agreed since covers the remaining class");

        decimal? DueTo(DateTimeOffset enrolledAt) => EnrollmentStatus.Confirmed.RefundDue(
                Prices.Standard, null, TrainingSessionStatus.Completed, null, [(first, given)],
                LostTeaching.Since(enrolledAt, session.CanceledOccurrences, []))
            .ShouldBeSuccess().AmountDue;
    }

    private static (TrainingOccurrence First, TrainingOccurrence Second) Days(TrainingSession session)
    {
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        return (days[0], days[1]);
    }

    private static void Unchanged(TrainingSession session, TrainerCalendar calendar)
    {
        session.Occurrences.Should().HaveCount(2);
        session.CanceledOccurrences.Should().BeEmpty();
        session.DomainEvents.OfType<TrainingOccurrenceCanceledDomainEvent>().Should().BeEmpty();
        calendar.Commitments.Should().HaveCount(2);
    }

    private static Shared.Common.Results.Result Cancel(TrainingSession session, TrainerCalendar calendar, TrainingOccurrence occurrence,
        DateTimeOffset? at = null, params TrainingOccurrenceId[] notGiven)
        => TrainingSessionPlanningDomainService.CancelOccurrence(
            session, calendar, occurrence.Id, Cancellations.ByTheTrainer(at ?? Moments.Now), notGiven);
}
