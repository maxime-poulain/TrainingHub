using AwesomeAssertions;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>One occurrence held in another place while the session keeps its own (SES-29, ADR 0195).</summary>
public sealed class OccurrenceVenueChangeTests
{
    private static readonly UserId Author = UserId.Generate();

    /// <summary>Only the occurrence moves, and the move stays on record with its author.</summary>
    [Fact]
    public void ChangeVenue_OfOneClass_LeavesEverythingElseAndKeepsATrace()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (first, second) = Days(session);
        Enroll(session, DeliveryChoice.Onsite);
        var delivery = session.Delivery!;
        var venue = Deliveries.Elsewhere(4);

        Move(session, calendar, first, venue).ShouldBeSuccess();

        session.Delivery.Should().Be(delivery);
        second.ReplacementVenue.Should().BeNull();
        first.ReplacementVenue.Should().Be(venue);
        first.Occupancy.Onsite.Should().Be(1);
        var change = first.VenueChanges.Should().ContainSingle().Which;
        change.PreviousVenue.Location.Should().Be(delivery.Location);
        change.PreviousVenue.Capacity.Should().Be(delivery.OnsiteCapacity);
        change.Reason.Should().Be(Deliveries.BurstPipe());
        change.ChangedBy.Should().Be(Author);
        change.ChangedAt.Should().Be(Moments.Now);
        calendar.Commitments.Single(item => item.TrainingOccurrenceId == first.Id).Address.Should().Be(venue.Location.Address);
        calendar.Commitments.Single(item => item.TrainingOccurrenceId == second.Id).Address.Should().Be(delivery.Location!.Address);
        session.DomainEvents.OfType<TrainingOccurrenceVenueChangedDomainEvent>().Should().ContainSingle().Which.Should().Be(
            new TrainingOccurrenceVenueChangedDomainEvent(session.Id, session.TrainingId, first.Id, session.TrainerId,
                session.TrainerId, change));
    }

    /// <summary>A second move leaves from the place of the first, and the usual place can be restored.</summary>
    [Fact]
    public void ChangeVenue_Again_StartsFromTheCurrentPlace()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (first, _) = Days(session);
        var usual = OccurrenceVenue.Create(session.Delivery!.Location!, session.Delivery.OnsiteCapacity!).ShouldBeSuccess();

        Move(session, calendar, first, Deliveries.Elsewhere()).ShouldBeSuccess();
        Move(session, calendar, first, Deliveries.Elsewhere()).ShouldContainError(TrainingSessionErrorCodes.VenueUnchanged);
        Move(session, calendar, first, usual).ShouldBeSuccess();

        first.VenueChanges.Select(change => change.PreviousVenue).Should().Equal(usual, Deliveries.Elsewhere());
        first.ReplacementVenue.Should().Be(usual);
    }

    /// <summary>The new room seats whoever holds a seat there that day.</summary>
    [Fact]
    public void ChangeVenue_ToARoomTooSmall_IsRefusedWithoutAnyChange()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (first, _) = Days(session);
        session.ChangeMinimumParticipants(MinimumParticipants.Create(1).ShouldBeSuccess()).ShouldBeSuccess();
        foreach (var _ in Enumerable.Range(0, 3))
        {
            Enroll(session, DeliveryChoice.Onsite);
        }

        Move(session, calendar, first, Deliveries.Elsewhere(2)).ShouldContainError(TrainingSessionErrorCodes.CapacityBelowOccupancy);

        first.VenueChanges.Should().BeEmpty();
        calendar.Commitments.Should().OnlyContain(item => item.Address == session.Delivery!.Location!.Address);
        session.DomainEvents.OfType<TrainingOccurrenceVenueChangedDomainEvent>().Should().BeEmpty();
        Move(session, calendar, first, Deliveries.Elsewhere(3)).ShouldBeSuccess();
    }

    /// <summary>A room below the session's minimum would cancel it at the close of enrollment.</summary>
    [Fact]
    public void ChangeVenue_BelowTheMinimumWhileEnrollmentIsOpen_IsRefused()
    {
        var (session, calendar) = Sessions.Published();

        Move(session, calendar, session.Occurrences.Single(), Deliveries.Elsewhere(1))
            .ShouldContainError(TrainingSessionErrorCodes.MinimumAboveCapacity);
    }

    /// <summary>The seats of the room the class moved to bound that class alone.</summary>
    [Fact]
    public void ReserveSeat_OnceAClassMovedToASmallerRoom_StopsAtThatRoom()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (first, _) = Days(session);
        Move(session, calendar, first, Deliveries.Elsewhere(2)).ShouldBeSuccess();
        Enroll(session, DeliveryChoice.Onsite);
        Enroll(session, DeliveryChoice.Onsite);

        EnrollResult(session, DeliveryChoice.Onsite).ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);

        EnrollResult(session, DeliveryChoice.Remote).ShouldBeSuccess();
    }

    /// <summary>There is no notice to give, and nothing left to move once the class has begun.</summary>
    [Fact]
    public void ChangeVenue_UntilTheClassStarts_IsAllowed()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (first, _) = Days(session);

        Move(session, calendar, first, Deliveries.Elsewhere(), first.Schedule.StartsAt)
            .ShouldContainError(TrainingSessionErrorCodes.VenueChangeTooLate);
        Move(session, calendar, first, Deliveries.Elsewhere(), first.Schedule.StartsAt.AddTicks(-1)).ShouldBeSuccess();
    }

    /// <summary>A class without a date has no journey and no room to check.</summary>
    [Fact]
    public void ChangeVenue_WhileANewDateIsAwaited_IsRefused()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (first, _) = Days(session);
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, first.Id, Moments.Now).ShouldBeSuccess();

        Move(session, calendar, first, Deliveries.Elsewhere())
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceAwaitsNewDate);
    }

    /// <summary>A remote session has no place, a draft changes its own, and an unknown class is nobody's.</summary>
    [Fact]
    public void ChangeVenue_WithoutAPublishedPlace_IsRefused()
    {
        var remote = Sessions.Published(Deliveries.Remote());
        var draft = Sessions.ReadyDraft();
        var (session, calendar) = Sessions.Published();

        Move(remote.Session, remote.Calendar, remote.Session.Occurrences.Single(), Deliveries.Elsewhere())
            .ShouldContainError(TrainingSessionErrorCodes.NoVenueToChange);
        Move(draft.Session, draft.Calendar, draft.Session.Occurrences.Single(), Deliveries.Elsewhere())
            .ShouldContainError(TrainingSessionErrorCodes.NotPublished);
        TrainingSessionPlanningDomainService.ChangeVenue(session, calendar, TrainingOccurrenceId.Generate(),
                Deliveries.Elsewhere(), Deliveries.BurstPipe(), Author, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.UnknownOccurrence);
    }

    /// <summary>The trainer who teaches the class must have the time to reach the new place.</summary>
    [Fact]
    public void ChangeVenue_ThatLeavesTheTrainerNoTimeToTravel_IsRefusedWithoutAnyChange()
    {
        var (session, calendar) = Sessions.Published();
        var day = session.Occurrences.Single();
        var next = OccurrenceSchedule.Create(day.Schedule.EndsAt.AddMinutes(15), day.Schedule.EndsAt.AddHours(2)).ShouldBeSuccess();
        var (following, _) = Sessions.DraftFor(calendar);
        TrainingSessionPlanningDomainService.PlanOccurrence(following, calendar, TrainingOccurrenceId.Generate(), next, Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ChangeDelivery(following, calendar, Deliveries.Onsite(), Moments.Now).ShouldBeSuccess();
        var farAway = OccurrenceVenue.Create(
            TrainingLocation.Create(PostalAddress.Create("Quai Arthur Rimbaud 1", "6000", "Charleroi").ShouldBeSuccess()).ShouldBeSuccess(),
            Deliveries.Seats(10)).ShouldBeSuccess();

        Move(session, calendar, day, farAway).ShouldContainError(TrainerCalendarErrorCodes.InsufficientTravelTime);

        day.VenueChanges.Should().BeEmpty();
        calendar.Commitments.Should().OnlyContain(item => item.Address == session.Delivery!.Location!.Address);
    }

    /// <summary>The journey checked is the one of the colleague who teaches the class.</summary>
    [Fact]
    public void ChangeVenue_TaughtByAColleague_MovesTheColleague()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (first, _) = Days(session);
        var colleague = TrainerCalendar.OpenFor(TrainerId.Generate());
        TrainingSessionPlanningDomainService.ProposeReplacement(
            session, colleague, UserId.Generate(), [first.Id], Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, colleague, session.Replacements.Single().Id, true, true,
            new Dictionary<TrainerId, TrainerCalendar> { [calendar.Id] = calendar }, Moments.Now, UserId.Generate()).ShouldBeSuccess();

        var responsible = () => Move(session, calendar, first, Deliveries.Elsewhere());
        responsible.Should().Throw<ArgumentException>();
        Move(session, colleague, first, Deliveries.Elsewhere()).ShouldBeSuccess();

        colleague.Commitments.Single().Address.Should().Be(Deliveries.Elsewhere().Location.Address);
        session.DomainEvents.OfType<TrainingOccurrenceVenueChangedDomainEvent>().Single().AssignedTrainerId.Should().Be(colleague.Id);
    }

    /// <summary>
    /// ENR-63. Whoever cannot reach the new place may follow the class remotely until it starts,
    /// which nobody else may do in the last forty-eight hours.
    /// </summary>
    [Fact]
    public void ChangeSeat_ToRemoteOnAMovedClass_IsAllowedUntilItStarts()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (first, second) = Days(session);
        var enrollment = Enroll(session, DeliveryChoice.Onsite);
        var late = first.Schedule.StartsAt.AddHours(-1);
        ChangeSeat(DeliveryChoice.Remote, late).ShouldContainError(TrainingSessionErrorCodes.SeatChangeTooLate);

        Move(session, calendar, first, Deliveries.Elsewhere(), late).ShouldBeSuccess();

        ChangeSeat(DeliveryChoice.Remote, late).ShouldBeSuccess();
        ChangeSeat(DeliveryChoice.Onsite, late).ShouldContainError(TrainingSessionErrorCodes.SeatChangeTooLate);
        enrollment.SeatChanges.Should().ContainSingle();
        second.Occupancy.Onsite.Should().Be(1);

        Result ChangeSeat(DeliveryChoice to, DateTimeOffset now) =>
            EnrollmentDomainService.ChangeSeat(session, enrollment, first.Id, to, now);
    }

    /// <summary>The trace of a move freezes the usual place as an enrollment does.</summary>
    [Fact]
    public void ChangeDelivery_OnceAClassMoved_KeepsThePlaceAndStillChangesTheCapacity()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (first, _) = Days(session);
        Move(session, calendar, first, Deliveries.Elsewhere(5)).ShouldBeSuccess();
        var elsewhere = DeliveryConfiguration.Create(DeliveryMode.Hybrid, Deliveries.Location("Rue Neuve 1"), Deliveries.Seats(10),
            Deliveries.RemoteRoom()).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, elsewhere, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.DeliveryFrozen);
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Hybrid(8), Moments.Now).ShouldBeSuccess();

        first.ReplacementVenue.Should().Be(Deliveries.Elsewhere(5));
        calendar.Commitments.Single(item => item.TrainingOccurrenceId == first.Id).Address
            .Should().Be(Deliveries.Elsewhere().Location.Address);
    }

    /// <summary>A reason says something, briefly.</summary>
    /// <param name="length">The length of the reason.</param>
    /// <param name="accepted">Whether it is accepted.</param>
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(500, true)]
    [InlineData(501, false)]
    public void VenueChangeReason_IsRequiredAndBounded(int length, bool accepted)
    {
        var result = VenueChangeReason.Create(new string('x', length));

        result.Match(_ => true, _ => false).Should().Be(accepted);
        VenueChangeReason.Create("   ").ShouldContainError(TrainingSessionErrorCodes.InvalidVenueChangeReason);
        VenueChangeReason.Create(" flooded ").ShouldBeSuccess().Value.Should().Be("flooded");
    }

    private static Result Move(
        TrainingSession session, TrainerCalendar calendar, TrainingOccurrence day, OccurrenceVenue venue, DateTimeOffset? now = null)
        => TrainingSessionPlanningDomainService.ChangeVenue(
            session, calendar, day.Id, venue, Deliveries.BurstPipe(), Author, now ?? Moments.Now);

    private static (TrainingOccurrence First, TrainingOccurrence Second) Days(TrainingSession session)
    {
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        return (days[0], days[1]);
    }

    private static Enrollment Enroll(TrainingSession session, DeliveryChoice seat) => EnrollResult(session, seat).ShouldBeSuccess();

    private static Result<Enrollment> EnrollResult(TrainingSession session, DeliveryChoice seat)
        => EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), UserId.Generate(), null, seat,
            new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now).GetAwaiter().GetResult();
}
