using AwesomeAssertions;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Interceptors;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.EventHandlers;

/// <summary>
/// A canceled session ends the enrollments that still held a seat in it, in the save that canceled
/// it, and still lists them as its participants (ADR 0135).
/// </summary>
public sealed class EnrollmentCancellationTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// Canceling a session cancels its confirmed enrollments with the session's own instant, leaves
    /// a withdrawn one withdrawn, and keeps the seats counted.
    /// </summary>
    [Fact]
    public async Task CancelingASession_EndsItsConfirmedEnrollmentsInTheSameSave()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = PublishedSessions.Planned(calendar, days: 30);
        var confirmed = PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));
        var withdrawn = PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));
        EnrollmentDomainService.Withdraw(session, withdrawn, Moments.Now).ShouldBeSuccess();
        await StoreAsync(calendar, session, confirmed, withdrawn);
        var canceledAt = Moments.Now.AddDays(1);

        await CancelAsync(session.Id, calendar.Id, canceledAt);

        var canceled = (await ReadAsync(confirmed.Id))!;
        canceled.Status.Should().Be(EnrollmentStatus.Canceled);
        canceled.CanceledAt.Should().Be(canceledAt);
        var stillWithdrawn = (await ReadAsync(withdrawn.Id))!;
        stillWithdrawn.Status.Should().Be(EnrollmentStatus.Withdrawn);
        stillWithdrawn.CanceledAt.Should().BeNull("a withdrawn enrollment was not ended by the session");
        (await ReadSessionAsync(session.Id))!.Occupancy.Total.Should().Be(1, "the seat is kept as a record of who held one");
    }

    /// <summary>
    /// The trainer still reads who held a seat in a canceled session, and not who had withdrawn.
    /// </summary>
    [Fact]
    public async Task ACanceledSession_StillListsTheParticipantsItEnded()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = PublishedSessions.Planned(calendar, days: 30);
        var confirmed = PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));
        var withdrawn = PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));
        EnrollmentDomainService.Withdraw(session, withdrawn, Moments.Now).ShouldBeSuccess();
        await StoreAsync(calendar, session, confirmed, withdrawn);

        await CancelAsync(session.Id, calendar.Id, Moments.Now);

        await using var context = _store.OpenSession();
        var participants = await new EnrollmentRepository(context)
            .GetParticipantPageBySessionAsync(session.Id, new PageRequest());
        participants.Items.Select(enrollment => enrollment.Id).Should().Equal(confirmed.Id);
    }

    private async Task StoreAsync(TrainerCalendar calendar, TrainingSession session, params Enrollment[] enrollments)
    {
        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        var enrollmentRepository = new EnrollmentRepository(context);

        foreach (var enrollment in enrollments)
        {
            enrollmentRepository.Add(enrollment);
        }

        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task CancelAsync(TrainingSessionId sessionId, TrainerId trainerId, DateTimeOffset at)
    {
        var dispatcher = new CancellationDispatcher();
        await using var context = _store.OpenSession(new DomainEventInterceptor(dispatcher));
        dispatcher.Context = context;
        var sessionRepository = new TrainingSessionRepository(context);
        var calendarRepository = new TrainerCalendarRepository(context);
        var session = (await sessionRepository.GetByIdAsync(sessionId))!;
        var calendar = (await calendarRepository.GetByTrainerIdAsync(trainerId))!;

        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(at)).ShouldBeSuccess();
        sessionRepository.Update(session);
        calendarRepository.Update(calendar);

        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<Enrollment?> ReadAsync(EnrollmentId id)
    {
        await using var context = _store.OpenSession();

        return await new EnrollmentRepository(context).GetByIdAsync(id);
    }

    private async Task<TrainingSession?> ReadSessionAsync(TrainingSessionId id)
    {
        await using var context = _store.OpenSession();

        return await new TrainingSessionRepository(context).GetByIdAsync(id);
    }

    /// <summary>
    /// The one reaction under test, dispatched the way the hosts dispatch it: before the save, over
    /// the context being saved.
    /// </summary>
    private sealed class CancellationDispatcher : IDomainEventDispatcher
    {
        public SchedulingDbContext Context { get; set; } = null!;

        public async Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
        {
            var handler = new CancelEnrollmentsWhenTrainingSessionCanceledDomainEventHandler(
                new TrainingSessionRepository(Context), new EnrollmentRepository(Context));

            foreach (var canceled in domainEvents.OfType<TrainingSessionCanceledDomainEvent>())
            {
                await handler.Handle(canceled, cancellationToken);
            }
        }
    }
}
