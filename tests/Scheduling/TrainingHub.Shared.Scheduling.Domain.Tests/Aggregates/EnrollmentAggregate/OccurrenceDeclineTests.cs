using AwesomeAssertions;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>
/// ENR-64 to ENR-66. A participant declines one occurrence moved since they enrolled, keeps the
/// others, and is owed its share of the price (ADR 0196).
/// </summary>
public sealed class OccurrenceDeclineTests
{
    private readonly TrainingSession _session;
    private readonly TrainerCalendar _calendar;
    private readonly Enrollment _enrollment;
    private readonly TrainingOccurrence _first;
    private readonly TrainingOccurrence _second;

    /// <summary>One participant enrolled in a session of two days.</summary>
    public OccurrenceDeclineTests()
    {
        (_session, _calendar) = Sessions.PublishedOverTwoDays();
        _enrollment = EnrollmentDomainService.EnrollAsync(_session, EnrollmentId.Generate(), UserId.Generate(), null,
                DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)
            .GetAwaiter().GetResult().ShouldBeSuccess();
        var days = _session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        (_first, _second) = (days[0], days[1]);
        _enrollment.ClearDomainEvents();
    }

    /// <summary>Declining gives back the seat for that occurrence alone, once, even after the session began.</summary>
    [Fact]
    public void Decline_AMovedOccurrence_GivesItsSeatBackOnceAndKeepsTheOthers()
    {
        Move(_second, 40).ShouldBeSuccess();
        var now = _first.Schedule.EndsAt;

        Decline(_second, _second.Schedule.StartsAt, now).ShouldBeSuccess();
        Decline(_second, _second.Schedule.StartsAt, now).ShouldContainError(EnrollmentErrorCodes.OccurrenceDeclined);

        _enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        var declined = _enrollment.DeclinedOccurrences.Should().ContainSingle().Subject;
        declined.Should().Be(DeclinedOccurrence.Create(_second.Id, _second.Schedule.StartsAt, now).ShouldBeSuccess());
        _enrollment.DomainEvents.Should().ContainSingle().Which.Should().Be(
            new ParticipantDeclinedOccurrenceDomainEvent(_enrollment.Id, _session.Id, _enrollment.Participant, declined));
        _second.Occupancy.Total.Should().Be(0);
        _first.Occupancy.Total.Should().Be(1);
        _session.Occupancy.Total.Should().Be(1, "the participant still takes part in the session");
    }

    /// <summary>An answer to a start the occurrence no longer has is refused, and so is one to a class without a date.</summary>
    [Fact]
    public void Decline_AnObsoleteProposal_IsRefusedUntilTheLatestIsRead()
    {
        Move(_second, 40).ShouldBeSuccess();
        var shown = _second.Schedule.StartsAt;
        Move(_second, 45).ShouldBeSuccess();

        Unchanged(Decline(_second, shown), EnrollmentErrorCodes.ProposalChanged);

        TrainingSessionPlanningDomainService.PostponeWithoutDate(_session, _calendar, _second.Id, Moments.Now.AddHours(1)).ShouldBeSuccess();
        Unchanged(Decline(_second, _second.Schedule.StartsAt), EnrollmentErrorCodes.ProposalChanged);
    }

    /// <summary>The answer is open until the new start, exclusive.</summary>
    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public void Decline_AroundTheNewStart_IsRefusedFromThatInstant(int ticks, bool accepted)
    {
        Move(_second, 40).ShouldBeSuccess();

        var result = Decline(_second, _second.Schedule.StartsAt, _second.Schedule.StartsAt.AddTicks(ticks));

        if (accepted)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            Unchanged(result, EnrollmentErrorCodes.DeclineTooLate);
        }
    }

    /// <summary>
    /// Nothing is there to decline while a class is held when the participant agreed to: never moved,
    /// moved before they enrolled, or moved back.
    /// </summary>
    [Fact]
    public void Decline_AClassHeldWhenAgreed_IsRefused()
    {
        var agreed = _second.Schedule;
        Unchanged(Decline(_second, agreed.StartsAt), EnrollmentErrorCodes.NothingToDecline);

        Move(_second, 40).ShouldBeSuccess();
        var later = EnrollLater();
        EnrollmentDomainService.DeclineOccurrence(_session, later, _second.Id, _second.Schedule.StartsAt, Moments.Now.AddHours(2))
            .ShouldContainError(EnrollmentErrorCodes.NothingToDecline);

        TrainingSessionPlanningDomainService.RescheduleOccurrence(_session, _calendar, _second.Id, agreed,
            RescheduleReason.Planned, UserId.Generate(), Moments.Now.AddHours(1)).ShouldBeSuccess();
        Unchanged(Decline(_second, agreed.StartsAt), EnrollmentErrorCodes.NothingToDecline);
    }

    /// <summary>OPEN-57. A class moved while under way was already attended in part, so it is not declined.</summary>
    [Fact]
    public void Decline_AnInterruptedClass_IsRefused()
    {
        TrainingSessionPlanningDomainService.RescheduleOccurrence(_session, _calendar, _first.Id, Moments.ScheduleIn(40),
            RescheduleReason.Unforeseen, UserId.Generate(), _first.Schedule.StartsAt.AddHours(1)).ShouldBeSuccess();

        Unchanged(Decline(_first, _first.Schedule.StartsAt, Moments.Now.AddDays(32)), EnrollmentErrorCodes.NothingToDecline);
    }

    /// <summary>Neither a canceled session, an ended enrollment nor an unknown class can be answered.</summary>
    [Fact]
    public void Decline_WithNoSeatToGiveBack_IsRefused()
    {
        Move(_second, 40).ShouldBeSuccess();
        EnrollmentDomainService.DeclineOccurrence(_session, _enrollment, TrainingOccurrenceId.Generate(), Moments.Now, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.UnknownOccurrence);
        var (other, _) = Sessions.Published();
        var foreign = () => EnrollmentDomainService.DeclineOccurrence(other, _enrollment, _second.Id, Moments.Now, Moments.Now);
        foreign.Should().Throw<ArgumentException>();

        var gone = EnrollLater();
        EnrollmentDomainService.Withdraw(_session, gone, Moments.Now).ShouldBeSuccess();
        EnrollmentDomainService.DeclineOccurrence(_session, gone, _second.Id, _second.Schedule.StartsAt, Moments.Now)
            .ShouldContainError(EnrollmentErrorCodes.NotActive);

        TrainingSessionPlanningDomainService.Cancel(_session, _calendar, Cancellations.ByTheTrainer(Moments.Now)).ShouldBeSuccess();
        Unchanged(Decline(_second, _second.Schedule.StartsAt), TrainingSessionErrorCodes.Canceled, seats: 1);
    }

    /// <summary>The seat given back is not given back again by a withdrawal or a departure.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Decline_ThenEndingTheEnrollment_ReleasesOnlyTheSeatsStillHeld(bool leaves)
    {
        Move(_second, 40).ShouldBeSuccess();
        Decline(_second, _second.Schedule.StartsAt).ShouldBeSuccess();

        var result = leaves
            ? EnrollmentDomainService.Leave(_session, _enrollment, _first.Schedule.StartsAt)
            : EnrollmentDomainService.Withdraw(_session, _enrollment, Moments.Now);

        result.ShouldBeSuccess();
        _second.Occupancy.Total.Should().Be(0);
        _session.Occupancy.Total.Should().Be(0);
    }

    /// <summary>The answer holds when the class moves again: the seat is free, and nothing more can be asked for it.</summary>
    [Fact]
    public void Decline_HoldsWhenTheClassMovesAgain()
    {
        Move(_second, 40).ShouldBeSuccess();
        Decline(_second, _second.Schedule.StartsAt).ShouldBeSuccess();
        Move(_second, 45).ShouldBeSuccess();

        Decline(_second, _second.Schedule.StartsAt).ShouldContainError(EnrollmentErrorCodes.OccurrenceDeclined);
        EnrollmentDomainService.ChangeSeat(_session, _enrollment, _second.Id, DeliveryChoice.Remote, Moments.Now)
            .ShouldContainError(EnrollmentErrorCodes.OccurrenceDeclined);
        _enrollment.DeclinedOccurrences.Should().ContainSingle();
        _second.Occupancy.Total.Should().Be(0);
    }

    /// <summary>A declined class expects nobody: its sheet does not list the participant as missing.</summary>
    [Fact]
    public void Decline_TakesTheParticipantOffTheSheetOfThatClassAlone()
    {
        Move(_second, 40).ShouldBeSuccess();
        Decline(_second, _second.Schedule.StartsAt).ShouldBeSuccess();

        AttendanceSheet.Open(_session, _second.Id, [_enrollment], _second.Schedule.StartsAt).ShouldBeSuccess()
            .Entries.Should().BeEmpty();
        AttendanceSheet.Open(_session, _first.Id, [_enrollment], _first.Schedule.StartsAt).ShouldBeSuccess()
            .Entries.Should().ContainSingle();
    }

    /// <summary>
    /// FIN-22. The declined class counts in full and as not delivered to whoever declined it, given to
    /// the others or not, recorded or not, and once even if it is canceled afterwards.
    /// </summary>
    [Fact]
    public void Decline_IsOwedProRataAtTheEnd_Once()
    {
        Move(_second, 40).ShouldBeSuccess();
        Decline(_second, _second.Schedule.StartsAt).ShouldBeSuccess();
        var given = OccurrenceOutcome.Given(_first.Schedule.EndsAt);

        DueWith((_first, given), (_second, OccurrenceOutcome.Given(_second.Schedule.EndsAt))).Should().Be(272.25m);
        DueWith((_first, given), (_second, null)).Should().Be(272.25m, "nothing waits for a record of a class not attended");

        TrainingSessionPlanningDomainService.CancelOccurrence(
            _session, _calendar, _second.Id, Cancellations.ByTheTrainer(Moments.Now), []).ShouldBeSuccess();
        DueWith((_first, given)).Should().Be(272.25m);

        decimal? DueWith(params (TrainingOccurrence, OccurrenceOutcome?)[] outcomes)
            => EnrollmentStatus.Confirmed.RefundDue(Prices.Standard, null, TrainingSessionStatus.Completed, null, outcomes,
                    LostTeaching.Since(_enrollment.EnrolledAt, _session.CanceledOccurrences, _enrollment.DeclinedOccurrences))
                .ShouldBeSuccess().AmountDue;
    }

    private void Unchanged(Result result, ErrorCode errorCode, int seats = 1)
    {
        result.ShouldContainError(errorCode);
        _enrollment.DeclinedOccurrences.Should().BeEmpty();
        _enrollment.DomainEvents.Should().BeEmpty();
        _first.Occupancy.Total.Should().BeGreaterThanOrEqualTo(seats);
        _second.Occupancy.Total.Should().BeGreaterThanOrEqualTo(seats);
    }

    private Enrollment EnrollLater()
        => EnrollmentDomainService.EnrollAsync(_session, EnrollmentId.Generate(), UserId.Generate(), null,
                DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now.AddHours(1))
            .GetAwaiter().GetResult().ShouldBeSuccess();

    private Result Move(TrainingOccurrence occurrence, int toDay)
        => TrainingSessionPlanningDomainService.RescheduleOccurrence(_session, _calendar, occurrence.Id,
            Moments.ScheduleIn(toDay), RescheduleReason.Planned, UserId.Generate(), Moments.Now.AddMinutes(1));

    private Result Decline(TrainingOccurrence occurrence, DateTimeOffset shown, DateTimeOffset? now = null)
        => EnrollmentDomainService.DeclineOccurrence(_session, _enrollment, occurrence.Id, shown, now ?? Moments.Now.AddHours(1));
}
