using AwesomeAssertions;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>
/// Which sessions of a training are offered, and in which order, read from a database through the
/// definition both stacks share (ADR 0128).
/// </summary>
public sealed class OfferedSessionsTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// The offered sessions of a training come back the enrollment closing soonest first; a draft, a
    /// canceled session, a session whose enrollment closed and another training's are left out.
    /// </summary>
    [Fact]
    public async Task TheOffer_IsTheOpenPublishedSessions_ClosingSoonestFirst()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var training = TrainingId.Generate();
        var closingLater = Planned(calendar, training, days: 30, closesInDays: 20);
        var closingSooner = Planned(calendar, training, days: 31, closesInDays: 10);
        var closed = Planned(calendar, training, days: 32, closesInDays: 2);
        var draft = Planned(calendar, training, days: 33, closesInDays: 5, publish: false);
        var canceled = Planned(calendar, training, days: 36, closesInDays: 6);
        TrainingSessionPlanningDomainService.Cancel(canceled, calendar, Cancellations.ByTheTrainer(Moments.Now)).ShouldBeSuccess();
        var otherTraining = Planned(calendar, TrainingId.Generate(), days: 35, closesInDays: 7);
        await StoreAsync(calendar, closingLater, closingSooner, closed, draft, canceled, otherTraining);

        await using var context = _store.OpenSession();
        var page = await new TrainingSessionRepository(context)
            .GetOfferedPageByTrainingAsync(training, Moments.Now.AddDays(3), new PageRequest());

        page.Items.Select(session => session.Id).Should().Equal(closingSooner.Id, closingLater.Id);
        page.TotalCount.Should().Be(2);
    }

    private static TrainingSession Planned(
        TrainerCalendar calendar,
        TrainingId training,
        int days,
        int closesInDays,
        bool publish = true)
    {
        var session = TrainingSession.CreateDraft(TrainingSessionId.Generate(), training, calendar.Id, null);
        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days), Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Onsite(), Moments.Now).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(
                EnrollmentPeriod.Create(Moments.Now.AddDays(-7), Moments.Now.AddDays(closesInDays)).ShouldBeSuccess(),
                Moments.Now)
            .ShouldBeSuccess();
        session.ChangeMinimumParticipants(MinimumParticipants.Create(2).ShouldBeSuccess()).ShouldBeSuccess();
        session.ChangePrice(Prices.Standard).ShouldBeSuccess();

        if (publish)
        {
            session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        }

        return session;
    }

    private async Task StoreAsync(TrainerCalendar calendar, params TrainingSession[] sessions)
    {
        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        var repository = new TrainingSessionRepository(context);

        foreach (var session in sessions)
        {
            repository.Add(session);
        }

        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }
}
