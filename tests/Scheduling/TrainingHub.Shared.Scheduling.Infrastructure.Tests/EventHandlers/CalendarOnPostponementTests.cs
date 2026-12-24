using AwesomeAssertions;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Interceptors;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.EventHandlers;

/// <summary>At a missed start, the assignment and calendar release commit with the postponement.</summary>
public sealed class CalendarOnPostponementTests
{
    /// <summary>
    /// The clock discovers a missed start in the principal's calendar, or of a class a substitute gave up. Only
    /// that class leaves its trainer's calendar.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MissedStart_ReleasesOnlyTheAffectedAppointment(bool substitute)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(item => item.Schedule.StartsAt).ToArray();
        var calendar = initial;
        if (substitute)
        {
            calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
            TrainingSessionPlanningDomainService.ProposeReplacement(session, calendar, UserId.Generate(),
                [days[0].Id, days[1].Id], Moments.Now).ShouldBeSuccess();
            TrainingSessionPlanningDomainService.AnswerReplacement(session, calendar, session.Replacements.Single().Id,
                true, true, new Dictionary<TrainerId, TrainerCalendar> { [initial.Id] = initial }, Moments.Now, UserId.Generate())
                .ShouldBeSuccess();
            TrainingSessionPlanningDomainService.GiveUpClass(session, calendar, days[0].Id, Moments.Now).ShouldBeSuccess();
        }
        else
        {
            session.RequestReplacement([days[0].Id], Moments.Now).ShouldBeSuccess();
        }

        await using (var seed = store.OpenSession())
        {
            seed.TrainingSessions.Add(session);
            seed.TrainerCalendars.Add(initial);
            if (substitute)
            {
                seed.TrainerCalendars.Add(calendar);
            }

            await seed.SaveChangesAsync();
        }

        var dispatcher = new PostponementDispatcher();
        await using (var context = store.OpenSession(new DomainEventInterceptor(dispatcher)))
        {
            dispatcher.Context = context;
            var sessions = new TrainingSessionRepository(context);
            var due = (await sessions.GetWithDueReplacementsAsync(days[0].Schedule.StartsAt, 10)).Single();
            due.ExpireReplacements(days[0].Schedule.StartsAt).ShouldBeSuccess();
            sessions.Update(due);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var stored = (await new TrainingSessionRepository(read).GetByIdAsync(session.Id))!;
        var first = stored.Occurrences.Single(item => item.Id == days[0].Id);
        first.PostponedAt.Should().Be(days[0].Schedule.StartsAt);
        first.ReplacementTrainerId.Should().BeNull();
        var calendars = new TrainerCalendarRepository(read);
        var former = (await calendars.GetByTrainerIdAsync(calendar.Id))!;
        former.Commitments.Single().TrainingOccurrenceId.Should().Be(days[1].Id);

        var owner = (await calendars.GetByTrainerIdAsync(initial.Id))!;
        var next = Moments.ScheduleIn(32);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(stored, owner, first.Id, next, RescheduleReason.Unforeseen,
            UserId.Generate(), days[0].Schedule.EndsAt).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ReleasePostponed(stored, owner, dispatcher.Change).ShouldBeSuccess();
        owner.Commitments.Single(item => item.TrainingOccurrenceId == first.Id).Schedule.Should().Be(next);
    }

    /// <summary>Run the actual calendar reaction in the same context as the session write.</summary>
    private sealed class PostponementDispatcher : IDomainEventDispatcher
    {
        public SchedulingDbContext Context { get; set; } = null!;

        public TrainerReplacementChangedDomainEvent Change { get; private set; } = null!;

        public async Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
        {
            var handler = new ReleaseCalendarWhenTrainerReplacementChangedDomainEventHandler(
                new TrainingSessionRepository(Context), new TrainerCalendarRepository(Context));
            foreach (var change in domainEvents.OfType<TrainerReplacementChangedDomainEvent>())
            {
                Change = change;
                await handler.Handle(change, cancellationToken);
            }
        }
    }
}
