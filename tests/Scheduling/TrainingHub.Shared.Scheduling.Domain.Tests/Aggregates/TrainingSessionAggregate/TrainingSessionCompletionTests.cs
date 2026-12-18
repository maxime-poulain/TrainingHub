using AwesomeAssertions;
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
}
