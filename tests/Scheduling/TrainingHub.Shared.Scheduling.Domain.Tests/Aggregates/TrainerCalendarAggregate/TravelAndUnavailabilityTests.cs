using AwesomeAssertions;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainerCalendarAggregate;

/// <summary>Travel and the trainer's private declarations (CAL-08 through CAL-11).</summary>
public sealed class TravelAndUnavailabilityTests
{
    private static readonly DateTimeOffset Start = Moments.Now.AddDays(30);

    /// <summary>The minimum is inclusive on either side of an onsite or hybrid commitment.</summary>
    [Theory]
    [InlineData(59, true)]
    [InlineData(59, false)]
    [InlineData(60, true)]
    [InlineData(60, false)]
    [InlineData(61, false)]
    public void TravelBetweenPlaces_RequiresAnHourInEitherOrder(int minutes, bool earlier)
    {
        var (_, calendar) = Sessions.ReadyDraft(Deliveries.Hybrid());
        var other = DraftAt(calendar, Elsewhere());
        var offset = earlier ? -60 - minutes : 180 + minutes;
        var before = calendar.Commitments.Single();
        other.ClearDomainEvents();

        var result = Plan(other, calendar, Slot(offset, 60));

        if (minutes < 60)
        {
            result.ShouldContainError(TrainerCalendarErrorCodes.InsufficientTravelTime);
            calendar.Commitments.Should().Equal(before);
            other.Occurrences.Should().BeEmpty();
            other.DomainEvents.Should().BeEmpty();
        }
        else
        {
            result.ShouldBeSuccess();
            calendar.Commitments.Should().HaveCount(2);
        }
    }

    /// <summary>Two sessions at one normalized address can touch.</summary>
    [Fact]
    public void SameAddress_AllowsBackToBackCommitments()
    {
        var (_, calendar) = Sessions.ReadyDraft();
        var other = DraftAt(calendar, Elsewhere("  RUE DE LA LOI 16  "));

        Plan(other, calendar, Slot(180, 60)).ShouldBeSuccess();
    }

    /// <summary>Online teaching cannot turn a short trip into a feasible journey.</summary>
    [Fact]
    public void InsertingRemoteTeaching_SubtractsTheTeachingTimeFromTheTrip()
    {
        var (_, calendar) = Sessions.ReadyDraft();
        Plan(DraftAt(calendar, Elsewhere()), calendar, Slot(300, 60)).ShouldBeSuccess();
        var online = DraftAt(calendar, Deliveries.Remote());

        Plan(online, calendar, Slot(210, 61)).ShouldContainError(TrainerCalendarErrorCodes.InsufficientTravelTime);
        Plan(online, calendar, Slot(210, 60)).ShouldBeSuccess();
    }

    /// <summary>Cleanup keeps the last place and online teaching until an hour was free.</summary>
    [Fact]
    public void Cleanup_KeepsTheLastPlaceWhileItCanStillPreventTravel()
    {
        var (_, calendar) = Sessions.ReadyDraft();
        Plan(DraftAt(calendar, Deliveries.Remote()), calendar, Slot(180, 90)).ShouldBeSuccess();
        var other = DraftAt(calendar, Elsewhere());
        var now = Start.AddMinutes(271);
        Plan(other, calendar, Moments.ScheduleIn(32), now).ShouldBeSuccess();

        Plan(other, calendar, Slot(329, 60), now).ShouldContainError(TrainerCalendarErrorCodes.InsufficientTravelTime);
        Plan(other, calendar, Slot(330, 60), now).ShouldBeSuccess();
        Plan(other, calendar, Moments.ScheduleIn(33), Start.AddMinutes(330)).ShouldBeSuccess();
        calendar.Commitments.Should().OnlyContain(item => item.Schedule.StartsAt >= Start.AddMinutes(330));
    }

    /// <summary>Supplying or replacing a delivery must leave every commitment feasible.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangingDelivery_RechecksAllPlacesBeforeChangingEitherAggregate(bool configured)
    {
        var (_, calendar) = Sessions.ReadyDraft();
        var session = configured ? DraftAt(calendar, Deliveries.Remote()) : Sessions.DraftFor(calendar).Session;
        Plan(session, calendar, Moments.ScheduleIn(31)).ShouldBeSuccess();
        Plan(session, calendar, Slot(180, 60)).ShouldBeSuccess();
        var previous = session.Delivery;
        var commitments = calendar.Commitments.ToArray();
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Elsewhere(), Moments.Now)
            .ShouldContainError(TrainerCalendarErrorCodes.InsufficientTravelTime);

        session.Delivery.Should().Be(previous);
        calendar.Commitments.Should().Equal(commitments);
        session.DomainEvents.Should().BeEmpty();
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Onsite(), Moments.Now)
            .ShouldBeSuccess();
        calendar.Commitments.Should().OnlyContain(item => item.Address == Deliveries.Location().Address);
    }

    /// <summary>A declaration leaves an existing occurrence alone but prevents its publication.</summary>
    [Fact]
    public void Declaration_BlocksPublicationWithoutChangingTheDraft()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        var commitment = calendar.Commitments.Single();
        var interval = Block();
        session.ClearDomainEvents();

        calendar.DeclareUnavailability(interval, Moments.Now).ShouldBeSuccess();
        session.PublishOnOffer(calendar, Moments.Now).ShouldContainError(TrainerCalendarErrorCodes.Unavailable);

        calendar.Commitments.Should().Equal(commitment);
        calendar.DomainEvents.Should().BeEmpty();
        session.Status.Should().Be(TrainingSessionStatus.Draft);
        session.DomainEvents.Should().BeEmpty();
        calendar.RemoveUnavailability(interval.Id, Moments.Now).ShouldBeSuccess();
        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
    }

    /// <summary>Touching intervals stay free and a refused move changes neither aggregate.</summary>
    [Fact]
    public void Unavailability_ProtectsTheOpenIntervalOnPlanningAndMoving()
    {
        var (session, calendar) = Sessions.Draft();
        calendar.DeclareUnavailability(Block(), Moments.Now).ShouldBeSuccess();
        Plan(session, calendar, Slot(-60, 60)).ShouldBeSuccess();
        Plan(session, calendar, Slot(60, 60)).ShouldBeSuccess();
        Plan(session, calendar, Slot(0, 60)).ShouldContainError(TrainerCalendarErrorCodes.Unavailable);
        var first = calendar.Commitments.First();
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, first.TrainingOccurrenceId, Slot(-60, 61), Moments.Now)
            .ShouldContainError(TrainerCalendarErrorCodes.Unavailable);

        calendar.Commitments.First().Should().Be(first);
        session.Occurrences.Should().Contain(item => item.Schedule == first.Schedule);
        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>Rescheduling cannot replace one conflict with another.</summary>
    [Fact]
    public void Rescheduling_RefusesABlockedDestinationWithoutAddingHistory()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        var commitment = calendar.Commitments.Single();
        calendar.DeclareUnavailability(Block(), Moments.Now).ShouldBeSuccess();
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, session.OnlyOccurrenceId(),
                Slot(1, 180), RescheduleReason.Planned, UserId.Generate(), Moments.Now)
            .ShouldContainError(TrainerCalendarErrorCodes.Unavailable);

        calendar.Commitments.Should().Equal(commitment);
        session.Occurrences.Single().Reschedules.Should().BeEmpty();
        session.DomainEvents.Should().BeEmpty();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, session.OnlyOccurrenceId(),
                Moments.ScheduleIn(37), RescheduleReason.Planned, UserId.Generate(), Moments.Now)
            .ShouldBeSuccess();
        calendar.Unavailabilities.Single().Overlaps(calendar.Commitments.Single().Schedule).Should().BeFalse();
    }

    /// <summary>The identity stays stable through a change. A successful write drops expired declarations.</summary>
    [Fact]
    public void Declarations_KeepTheirIdentityUntilRemovalOrExpiry()
    {
        var (_, calendar) = Sessions.Draft();
        var interval = Block();
        var next = Unavailability.Create(interval.Id, Start, Start.AddDays(1)).ShouldBeSuccess();
        calendar.ChangeUnavailability(next, Moments.Now).ShouldContainError(ErrorCodes.NotFound);
        calendar.RemoveUnavailability(interval.Id, Moments.Now).ShouldContainError(ErrorCodes.NotFound);
        calendar.DeclareUnavailability(interval, interval.EndsAt).ShouldContainError(TrainerCalendarErrorCodes.InvalidUnavailability);
        calendar.DeclareUnavailability(interval, Moments.Now).ShouldBeSuccess();
        calendar.DeclareUnavailability(interval, Moments.Now).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        calendar.ChangeUnavailability(next, Moments.Now).ShouldBeSuccess();
        calendar.Unavailabilities.Should().Equal(next);
        var later = Unavailability.Create(UnavailabilityId.Generate(), next.EndsAt, Start.AddDays(2)).ShouldBeSuccess();
        calendar.DeclareUnavailability(later, next.EndsAt).ShouldBeSuccess();
        calendar.Unavailabilities.Should().Equal(later);
    }

    /// <summary>Both invalid wall times are reported. A whole spring transition day lasts 23 hours.</summary>
    [Fact]
    public void Declarations_ResolveBothBrusselsEndpointsIndependently()
    {
        var id = UnavailabilityId.Generate();
        Unavailability.Create(id, Start, Start).ShouldContainError(TrainerCalendarErrorCodes.InvalidUnavailability);
        Unavailability.Create(id, Start, Moments.Now).ShouldContainError(TrainerCalendarErrorCodes.InvalidUnavailability);
        var spring = new DateOnly(2027, 3, 28);
        var autumn = new DateOnly(2027, 10, 31);
        var result = Unavailability.CreateInBrusselsTime(id, spring, new(2, 30), autumn, new(2, 30));
        result.ShouldContainError(TrainingSessionErrorCodes.LocalTimeDoesNotExist);
        result.ShouldContainError(TrainingSessionErrorCodes.LocalTimeIsAmbiguous);
        var day = Unavailability.CreateInBrusselsTime(id, spring, default, spring.AddDays(1), default).ShouldBeSuccess();
        (day.EndsAt - day.StartsAt).Should().Be(TimeSpan.FromHours(23));
    }

    /// <summary>A conflict arising after preview refuses the entire selection on either calendar rule.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RepeatedDates_RecheckTravelAndAvailabilityBeforeSavingAnything(bool travel)
    {
        var (_, calendar) = Sessions.ReadyDraft(Deliveries.Hybrid());
        var other = DraftAt(calendar, Elsewhere());
        var slot = Slot(240, 60);
        var original = calendar.Commitments.Single();
        CalendarAvailability.Check(calendar.Commitments, calendar.Unavailabilities, slot,
            other.Delivery!.Location!.Address).ShouldBeSuccess();

        if (travel)
        {
            var remote = DraftAt(calendar, Deliveries.Remote());
            Plan(remote, calendar, Slot(190, 20)).ShouldBeSuccess();
        }
        else
        {
            var period = Unavailability.Create(UnavailabilityId.Generate(), slot.StartsAt, slot.EndsAt).ShouldBeSuccess();
            calendar.DeclareUnavailability(period, Moments.Now).ShouldBeSuccess();
        }

        var before = calendar.Commitments.ToArray();
        var error = travel ? TrainerCalendarErrorCodes.InsufficientTravelTime : TrainerCalendarErrorCodes.Unavailable;
        CalendarAvailability.Check(calendar.Commitments, calendar.Unavailabilities, slot,
            other.Delivery.Location.Address).ShouldContainError(error);
        TrainingSessionPlanningDomainService.AddOccurrences(other, calendar,
            [Result<OccurrenceSchedule>.Success(Moments.ScheduleIn(31)), Result<OccurrenceSchedule>.Success(slot)],
            Moments.Now).ShouldContainError(error);
        other.Occurrences.Should().BeEmpty();
        calendar.Commitments.Should().Equal(before).And.Contain(original);
    }

    private static TrainingSession DraftAt(TrainerCalendar calendar, DeliveryConfiguration delivery)
    {
        var session = Sessions.DraftFor(calendar).Session;
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, delivery, Moments.Now).ShouldBeSuccess();
        return session;
    }

    private static DeliveryConfiguration Elsewhere(string street = "Rue du Trône 1")
        => DeliveryConfiguration.Create(DeliveryMode.Onsite, Deliveries.Location(street), Deliveries.Seats(5)).ShouldBeSuccess();

    private static OccurrenceSchedule Slot(int offset, int minutes)
        => OccurrenceSchedule.Create(Start.AddMinutes(offset), Start.AddMinutes(offset + minutes)).ShouldBeSuccess();

    private static Result Plan(TrainingSession session, TrainerCalendar calendar, OccurrenceSchedule schedule, DateTimeOffset? now = null)
        => TrainingSessionPlanningDomainService.PlanOccurrence(
            session, calendar, TrainingOccurrenceId.Generate(), schedule, now ?? Moments.Now);

    private static Unavailability Block()
        => Unavailability.Create(UnavailabilityId.Generate(), Start, Start.AddHours(1)).ShouldBeSuccess();
}
