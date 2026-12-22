using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Interceptors;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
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
        Accommodations.Ask(session, confirmed).ShouldBeSuccess();
        await StoreAsync(calendar, session, confirmed, withdrawn);
        var canceledAt = Moments.Now.AddDays(1);

        await CancelAsync(session.Id, calendar.Id, canceledAt);

        var canceled = (await ReadAsync(confirmed.Id))!;
        canceled.Status.Should().Be(EnrollmentStatus.Canceled);
        canceled.CanceledAt.Should().Be(canceledAt);
        canceled.AccommodationRequest.Should().BeNull("a request goes with its enrollment (ENR-88)");
        var stillWithdrawn = (await ReadAsync(withdrawn.Id))!;
        stillWithdrawn.Status.Should().Be(EnrollmentStatus.Withdrawn);
        stillWithdrawn.CanceledAt.Should().BeNull("a withdrawn enrollment was not ended by the session");
        (await ReadSessionAsync(session.Id))!.Occupancy.Total.Should().Be(1, "the seat is kept as a record of who held one");
    }

    /// <summary>A missing sheet and an absence leave delivery unknown until the outcome is recorded.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AfterAStartedDay_OnlyNotGivenEstablishesTheFullRefund(bool given)
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var first = session.Occurrences.MinBy(day => day.FirstStart)!;
        var enrollment = PublishedSessions.Enroll(session, UserId.Generate());
        await StoreAsync(calendar, session, enrollment);
        var end = first.Schedule.EndsAt;

        // Only the enrollment reaction runs in this fixture, reproducing a legacy missing sheet.
        await CancelAsync(session.Id, calendar.Id, end);
        var missing = await ReadRefundAsync(enrollment.Id);
        missing.RefundPending.Should().BeTrue();
        missing.FullRefundDue.Should().BeNull();
        missing.PartialRefundDue.Should().BeNull();

        var sheet = AttendanceSheet.Open(session, first.Id, [enrollment], first.FirstStart).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Absent, UserId.Generate(), first.FirstStart).ShouldBeSuccess();
        await using (var context = _store.OpenSession())
        {
            new AttendanceSheetRepository(context).Add(sheet);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        (await ReadRefundAsync(enrollment.Id)).RefundPending.Should().BeTrue("an absence says nothing about delivery");
        await using (var context = _store.OpenSession())
        {
            var sheets = new AttendanceSheetRepository(context);
            var stored = (await sheets.GetByOccurrenceAsync(first.Id))!;
            var result = given
                ? stored.Close(end.AddHours(1))
                : stored.DeclareNotGiven(NotGivenCause.Other, null, end.AddHours(1));
            result.ShouldBeSuccess();
            sheets.Update(stored);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        var established = await ReadRefundAsync(enrollment.Id);
        established.RefundPending.Should().BeFalse();
        established.FullRefundDue.Should().Be(given ? null : 544.50m);
        established.PartialRefundDue.Should().Be(given ? 272.25m : null);
    }

    private async Task<EnrollmentRefundDto> ReadRefundAsync(EnrollmentId id)
    {
        await using var context = _store.OpenSession();
        var amounts = await new EnrollmentRefundQuery(context).GetByEnrollmentIdsAsync([id.Value]);
        return amounts[id.Value];
    }

    /// <summary>Cancellation on leap day expires before the planned end, at the same UTC time on February 28.</summary>
    [Fact]
    public async Task CanceledRosterExpiresAtTheLeapDayAnniversary()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = PublishedSessions.Planned(calendar, days: 371);
        var confirmed = PublishedSessions.Enroll(session, UserId.Generate());
        await StoreAsync(calendar, session, confirmed);
        var canceledAt = new DateTimeOffset(2028, 2, 29, 8, 0, 0, TimeSpan.Zero);
        await CancelAsync(session.Id, calendar.Id, canceledAt);

        await using var context = _store.OpenSession();
        var repository = new EnrollmentRepository(context);
        var deadline = canceledAt.AddMonths(24);
        var before = await repository.GetParticipantPageBySessionAsync(session.Id, new PageRequest(), deadline.AddSeconds(-1));
        var expired = await repository.GetParticipantPageBySessionAsync(session.Id, new PageRequest(), deadline);
        before.TotalCount.Should().Be(1);
        expired.TotalCount.Should().Be(0);
        (await repository.GetParticipantsBySessionAsync(session.Id)).Should().ContainSingle();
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
            .GetParticipantPageBySessionAsync(session.Id, new PageRequest(), Moments.Now);
        participants.Items.Select(enrollment => enrollment.Id).Should().Equal(confirmed.Id);
    }

    /// <summary>
    /// The read model says when an enrollment ended with its session, the same way both stacks read
    /// it, and says no such instant for the enrollment its participant had withdrawn from.
    /// </summary>
    [Fact]
    public async Task ACanceledEnrollment_ReadsWhenItsSessionWasCanceled_InBothStacks()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = PublishedSessions.Planned(calendar, days: 30);
        var confirmed = PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));
        var withdrawn = PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));
        EnrollmentDomainService.Withdraw(session, withdrawn, Moments.Now).ShouldBeSuccess();
        await StoreAsync(calendar, session, confirmed, withdrawn);
        var canceledAt = Moments.Now.AddDays(1);

        await CancelAsync(session.Id, calendar.Id, canceledAt);

        (await ReadBothWaysAsync(confirmed.Id)).Should().AllSatisfy(dto =>
        {
            dto.Status.Should().Be(EnrollmentStatus.Canceled.Name);
            dto.CanceledAt.Should().Be(canceledAt);
            dto.WithdrawnAt.Should().BeNull("its participant never withdrew");
        });
        (await ReadBothWaysAsync(withdrawn.Id)).Should().AllSatisfy(dto =>
        {
            dto.Status.Should().Be(EnrollmentStatus.Withdrawn.Name);
            dto.CanceledAt.Should().BeNull("a withdrawn enrollment was not ended by the session");
            dto.WithdrawnAt.Should().Be(Moments.Now);
        });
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

    // The layered stack's read, then the CQRS stack's, from two sessions of their own.
    private async Task<EnrollmentDto[]> ReadBothWaysAsync(EnrollmentId id)
    {
        await using var loading = _store.OpenSession();
        var mapped = (await new EnrollmentRepository(loading).GetByIdAsync(id))!.ToDto();

        await using var projecting = _store.OpenSession();
        var projected = await projecting.Enrollments
            .AsNoTracking()
            .Where(enrollment => enrollment.Id == id)
            .Select(EnrollmentProjections.ToDtoExpression)
            .SingleAsync();

        return [mapped, projected];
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
