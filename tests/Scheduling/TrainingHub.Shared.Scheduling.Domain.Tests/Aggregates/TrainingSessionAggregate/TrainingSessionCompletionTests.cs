using AwesomeAssertions;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Behavior covered for <see cref="TrainingSession.Complete"/>: a published session becomes
/// completed once every one of its days has an outcome, once, and never otherwise (ADR 0145).
/// </summary>
public sealed class TrainingSessionCompletionTests
{
    /// <summary>
    /// With an outcome for every day, the session becomes completed and says so once.
    /// </summary>
    [Fact]
    public void Complete_WhenEveryDayHasAnOutcome_CompletesTheSessionAndRaisesTheEventOnce()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        session.ClearDomainEvents();
        var days = session.Occurrences.Select(occurrence => occurrence.Id).ToList();

        session.Complete(days).ShouldBeSuccess();
        session.Complete(days).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Completed);
        session.DomainEvents.Should().ContainSingle().Which.Should().Be(new TrainingSessionCompletedDomainEvent(session.Id));
    }

    /// <summary>
    /// A day without an outcome keeps the session as it is.
    /// </summary>
    [Fact]
    public void Complete_WhenADayHasNoOutcomeYet_LeavesTheSessionPublished()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        session.ClearDomainEvents();

        session.Complete([session.Occurrences.First().Id]).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published);
        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// A canceled session never becomes completed, whatever its days hold.
    /// </summary>
    [Fact]
    public void Complete_ForACanceledSession_LeavesItCanceled()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now)).ShouldBeSuccess();

        session.Complete([.. session.Occurrences.Select(occurrence => occurrence.Id)]).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Canceled);
    }

    /// <summary>
    /// A completed session, like a canceled one, refuses every change, whether somebody joined it or
    /// not (ADR 0145).
    /// </summary>
    [Fact]
    public async Task ACompletedSession_RefusesEveryChange()
    {
        var (session, calendar) = Sessions.Published();
        var occurrenceId = session.OnlyOccurrenceId();
        session.Complete([occurrenceId]).ShouldBeSuccess();

        Result[] refusals =
        [
            TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now)),
            await TrainingSessionPlanningDomainService.PublishAsync(session, calendar, Offers.OnOffer, Moments.Now),
            session.Unpublish(Moments.Now),
            TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 40), Moments.Now),
            TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                session, calendar, occurrenceId, Moments.ScheduleIn(days: 40), Moments.Now),
            TrainingSessionPlanningDomainService.RemoveOccurrence(session, calendar, occurrenceId, Moments.Now),
            TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar,
                occurrenceId, Moments.ScheduleIn(days: 40), RescheduleReason.Planned, UserId.Generate(), Moments.Now),
            TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Remote(), Moments.Now),
            session.ChangeEnrollmentPeriod(Moments.OpenEnrollment(), Moments.Now),
            session.ChangeMinimumParticipants(MinimumParticipants.Create(2).ShouldBeSuccess()),
            session.ChangePrice(Prices.Standard),
            session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now),
        ];

        foreach (var result in refusals)
        {
            result.ShouldContainError(TrainingSessionErrorCodes.Completed);
        }

        session.Status.Should().Be(TrainingSessionStatus.Completed);
        session.Occurrences.Should().ContainSingle();
    }
}
