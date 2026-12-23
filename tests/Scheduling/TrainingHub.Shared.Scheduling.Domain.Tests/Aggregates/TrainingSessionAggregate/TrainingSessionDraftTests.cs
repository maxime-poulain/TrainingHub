using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Behavior covered for a <c>TrainingSession</c> while it is being prepared.
/// </summary>
public sealed class TrainingSessionDraftTests
{
    /// <summary>
    /// Create draft, a training and a trainer, starts empty.
    /// </summary>
    [Fact]
    public void CreateDraft_ATrainingAndATrainer_StartsEmpty()
    {
        var trainingId = TrainingId.Generate();
        var trainerId = TrainerId.Generate();

        var session = TrainingSession.CreateDraft(TrainingSessionId.Generate(), trainingId, trainerId, null);

        session.Status.Should().Be(TrainingSessionStatus.Draft);
        session.TrainingId.Should().Be(trainingId);
        session.TrainerId.Should().Be(trainerId);
        session.Occurrences.Should().BeEmpty();
        session.Delivery.Should().BeNull();
        session.EnrollmentPeriod.Should().BeNull();
        session.MinimumParticipants.Should().BeNull();
        session.Price.Should().BeNull();
        session.Occupancy.Should().Be(SeatOccupancy.Empty);
        session.HasEverHadAnEnrollment.Should().BeFalse();
    }

    /// <summary>
    /// Create draft, a price its training suggests, starts from it and then keeps its own.
    /// </summary>
    [Fact]
    public void CreateDraft_APriceItsTrainingSuggests_StartsFromItThenKeepsItsOwn()
    {
        var session = TrainingSession.CreateDraft(
            TrainingSessionId.Generate(), TrainingId.Generate(), TrainerId.Generate(), Prices.Standard);

        session.Price.Should().Be(Prices.Standard);

        var negotiated = Price.Create(400m, 21).ShouldBeSuccess();
        session.ChangePrice(negotiated).ShouldBeSuccess();
        session.Price.Should().Be(negotiated, "the suggestion was where the session started, not a price it follows");
    }

    /// <summary>
    /// Schedule occurrence, a free future slot, adds the occurrence.
    /// </summary>
    [Fact]
    public void PlanOccurrence_AFreeFutureSlot_AddsTheOccurrence()
    {
        var (session, calendar) = Sessions.Draft();
        var occurrenceId = TrainingOccurrenceId.Generate();
        var schedule = Moments.ScheduleIn(days: 30);

        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, occurrenceId, schedule, Moments.Now)
            .ShouldBeSuccess();

        var occurrence = session.Occurrences.Should().ContainSingle().Subject;
        occurrence.Id.Should().Be(occurrenceId);
        occurrence.Schedule.Should().Be(schedule);
        occurrence.Reschedules.Should().BeEmpty();
    }

    /// <summary>
    /// Schedule occurrence, a start that is not in the future, is refused.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public void PlanOccurrence_AStartThatIsNotInTheFuture_IsRefused(int days)
    {
        var (session, calendar) = Sessions.Draft();

        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceInThePast);

        session.Occurrences.Should().BeEmpty();
    }

    /// <summary>
    /// Schedule occurrence, a slot overlapping another occurrence, is refused.
    /// </summary>
    [Fact]
    public void PlanOccurrence_ASlotOverlappingAnotherOccurrence_IsRefused()
    {
        var (session, calendar) = Sessions.ReadyDraft();

        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 30, hours: 2), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.OccurrencesOverlap);

        session.Occurrences.Should().ContainSingle();
    }

    /// <summary>
    /// Schedule occurrence, a slot starting as another ends, is accepted.
    /// </summary>
    [Fact]
    public void PlanOccurrence_ASlotStartingAsAnotherEnds_IsAccepted()
    {
        var (session, calendar) = Sessions.ReadyDraft();

        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 30, hours: 3), Moments.Now)
            .ShouldBeSuccess();

        session.Occurrences.Should().HaveCount(2);
    }

    /// <summary>
    /// Schedule occurrence, an identifier already used, is refused.
    /// </summary>
    [Fact]
    public void PlanOccurrence_AnIdentifierAlreadyUsed_IsRefused()
    {
        var (session, calendar) = Sessions.ReadyDraft();

        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, session.OnlyOccurrenceId(), Moments.ScheduleIn(days: 40), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.DuplicateOccurrence);
    }

    /// <summary>
    /// Change occurrence schedule, on a draft, replaces the schedule and keeps no trace.
    /// </summary>
    [Fact]
    public void ChangeOccurrenceSchedule_OnADraft_ReplacesTheScheduleAndKeepsNoTrace()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        var schedule = Moments.ScheduleIn(days: 35);

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, session.OnlyOccurrenceId(), schedule, Moments.Now)
            .ShouldBeSuccess();

        var occurrence = session.Occurrences.Single();
        occurrence.Schedule.Should().Be(schedule);
        occurrence.Reschedules.Should().BeEmpty();
    }

    /// <summary>
    /// Change occurrence schedule, a slot overlapping its own previous one, is accepted.
    /// </summary>
    /// <remarks>
    /// An occurrence is never compared with itself: pushing a sitting back by an hour would
    /// otherwise be refused for overlapping the sitting being moved.
    /// </remarks>
    [Fact]
    public void ChangeOccurrenceSchedule_ASlotOverlappingItsOwnPreviousOne_IsAccepted()
    {
        var (session, calendar) = Sessions.ReadyDraft();

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, session.OnlyOccurrenceId(), Moments.ScheduleIn(days: 30, hours: 1), Moments.Now)
            .ShouldBeSuccess();
    }

    /// <summary>
    /// Change occurrence schedule and remove occurrence, an unknown occurrence, is refused.
    /// </summary>
    [Fact]
    public void ChangeOccurrenceScheduleAndRemoveOccurrence_AnUnknownOccurrence_IsRefused()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        var unknown = TrainingOccurrenceId.Generate();

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, unknown, Moments.ScheduleIn(days: 35), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.UnknownOccurrence);
        TrainingSessionPlanningDomainService.RemoveOccurrence(session, calendar, unknown, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.UnknownOccurrence);
    }

    /// <summary>
    /// Remove occurrence, the last one of a draft, is accepted.
    /// </summary>
    [Fact]
    public void RemoveOccurrence_TheLastOneOfADraft_IsAccepted()
    {
        var (session, calendar) = Sessions.ReadyDraft();

        TrainingSessionPlanningDomainService.RemoveOccurrence(
                session, calendar, session.OnlyOccurrenceId(), Moments.Now)
            .ShouldBeSuccess();

        session.Occurrences.Should().BeEmpty();
    }

    /// <summary>
    /// Change minimum participants, more than the room seats in a session held in a room alone, is
    /// refused.
    /// </summary>
    [Fact]
    public void ChangeMinimumParticipants_MoreThanTheRoomSeats_IsRefused()
    {
        var (session, _) = Sessions.ReadyDraft(Deliveries.Onsite(seats: 10));

        session.ChangeMinimumParticipants(MinimumParticipants.Create(11).ShouldBeSuccess())
            .ShouldContainError(TrainingSessionErrorCodes.MinimumAboveCapacity);
        session.ChangeMinimumParticipants(MinimumParticipants.Create(10).ShouldBeSuccess())
            .ShouldBeSuccess();

        session.MinimumParticipants!.Count.Should().Be(10);
    }

    /// <summary>
    /// Change minimum participants, with a remote room, is not bounded by the room: whoever finds it
    /// full follows remotely. Taking the remote room away brings the bound back.
    /// </summary>
    [Fact]
    public void ChangeMinimumParticipants_WithARemoteRoom_IsNotBoundedByTheRoom()
    {
        var (session, calendar) = Sessions.ReadyDraft(Deliveries.Hybrid(onsiteSeats: 4));

        session.ChangeMinimumParticipants(MinimumParticipants.Create(50).ShouldBeSuccess()).ShouldBeSuccess();

        session.MinimumParticipants!.Count.Should().Be(50);
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Onsite(seats: 4), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.MinimumAboveCapacity);
    }

    /// <summary>
    /// Change delivery, fewer seats than the minimum, is refused.
    /// </summary>
    [Fact]
    public void ChangeDelivery_FewerSeatsThanTheMinimum_IsRefused()
    {
        var (session, calendar) = Sessions.ReadyDraft(Deliveries.Onsite(seats: 10));
        session.ChangeMinimumParticipants(MinimumParticipants.Create(8).ShouldBeSuccess()).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Onsite(seats: 6), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.MinimumAboveCapacity);

        session.Delivery.Should().Be(Deliveries.Onsite(seats: 10));
    }

    /// <summary>
    /// Change delivery, on a draft, may change the mode and the place.
    /// </summary>
    [Fact]
    public void ChangeDelivery_OnADraft_MayChangeTheModeAndThePlace()
    {
        var (session, calendar) = Sessions.ReadyDraft(Deliveries.Onsite());

        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Remote(), Moments.Now).ShouldBeSuccess();

        session.Delivery!.Mode.Should().Be(DeliveryMode.Remote);
    }
}
