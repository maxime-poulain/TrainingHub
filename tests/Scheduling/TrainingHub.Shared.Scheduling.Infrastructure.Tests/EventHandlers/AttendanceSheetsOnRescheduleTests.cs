using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Interceptors;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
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

/// <summary>
/// A day moved while it was under way takes its attendance sheet along, in the save that moved it,
/// and keeps the marks already taken (ADR 0150).
/// </summary>
public sealed class AttendanceSheetsOnRescheduleTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// The trainer opened the day's sheet and marked a participant, then moved the day for an
    /// unforeseen reason: the sheet holds the day's new schedule, with its mark.
    /// </summary>
    [Fact]
    public async Task ADayMovedWhileUnderWay_MovesItsSheet_AndKeepsTheMarks()
    {
        var (calendar, session, enrollment) = await StoreASessionAsync();
        var day = session.Occurrences.Single();
        var during = day.Schedule.StartsAt.AddHours(1);
        var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], during).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, UserId.Generate(), during).ShouldBeSuccess();
        await AddSheetAsync(sheet);
        var later = Moments.ScheduleIn(days: 37);

        await RescheduleAsync(session.Id, calendar.Id, day.Id, later, during);

        var moved = (await ReadSheetAsync(day.Id))!;
        moved.Schedule.Should().Be(later);
        moved.Entries.Single().Mark.Should().Be(AttendanceMark.Present);

        await using var read = _store.OpenSession();
        var loaded = (await new TrainingSessionRepository(read).GetByIdAsync(session.Id))!;
        var participantDay = loaded.ToEnrollmentSessionDto().Occurrences.Single();
        participantDay.StartsAt.Should().Be(later.StartsAt);
        participantDay.InterruptedStart.Should().Be(day.Schedule.StartsAt);
        participantDay.SeatChangesUntil.Should().Be(day.Schedule.StartsAt - TrainingSession.SeatChangeNotice);

        var projected = await read.TrainingSessions.AsNoTracking()
            .Where(candidate => candidate.Id == session.Id)
            .Select(EnrollmentSessionProjections.ToEnrollmentSessionDtoExpression)
            .SingleAsync();
        projected.Occurrences.Single().Should().BeEquivalentTo(participantDay);
        EnrollmentDomainService.Withdraw(loaded, enrollment, during.AddMinutes(1))
            .ShouldContainError(EnrollmentErrorCodes.SessionStarted);
    }

    /// <summary>
    /// A day nobody opened has no sheet, and moving it opens none.
    /// </summary>
    [Fact]
    public async Task ADayWithoutASheet_IsMovedWithoutOne()
    {
        var (calendar, session, _) = await StoreASessionAsync();
        var day = session.Occurrences.Single();

        await RescheduleAsync(session.Id, calendar.Id, day.Id, Moments.ScheduleIn(days: 37), Moments.Now);

        (await ReadSheetAsync(day.Id)).Should().BeNull();
    }

    private async Task<(TrainerCalendar Calendar, TrainingSession Session, Enrollment Enrollment)> StoreASessionAsync()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = PublishedSessions.Planned(calendar, days: 30);
        var enrollment = PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));

        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        new EnrollmentRepository(context).Add(enrollment);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        return (calendar, session, enrollment);
    }

    private async Task AddSheetAsync(AttendanceSheet sheet)
    {
        await using var context = _store.OpenSession();
        new AttendanceSheetRepository(context).Add(sheet);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task RescheduleAsync(
        TrainingSessionId sessionId, TrainerId trainerId, TrainingOccurrenceId dayId, OccurrenceSchedule schedule, DateTimeOffset at)
    {
        var dispatcher = new RescheduleDispatcher();
        await using var context = _store.OpenSession(new DomainEventInterceptor(dispatcher));
        dispatcher.Context = context;
        var sessionRepository = new TrainingSessionRepository(context);
        var calendarRepository = new TrainerCalendarRepository(context);
        var session = (await sessionRepository.GetByIdAsync(sessionId))!;
        var calendar = (await calendarRepository.GetByTrainerIdAsync(trainerId))!;

        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar, dayId, schedule, RescheduleReason.Unforeseen, UserId.Generate(), at)
            .ShouldBeSuccess();
        sessionRepository.Update(session);
        calendarRepository.Update(calendar);

        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<AttendanceSheet?> ReadSheetAsync(TrainingOccurrenceId day)
    {
        await using var context = _store.OpenSession();

        return await new AttendanceSheetRepository(context).GetByOccurrenceAsync(day);
    }

    /// <summary>
    /// The one reaction under test, dispatched the way the hosts dispatch it: before the save, over
    /// the context being saved.
    /// </summary>
    private sealed class RescheduleDispatcher : IDomainEventDispatcher
    {
        public SchedulingDbContext Context { get; set; } = null!;

        public async Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
        {
            var handler = new RescheduleTheSheetWhenTrainingOccurrenceRescheduledDomainEventHandler(new AttendanceSheetRepository(Context));

            foreach (var moved in domainEvents.OfType<TrainingOccurrenceRescheduledDomainEvent>())
            {
                await handler.Handle(moved, cancellationToken);
            }
        }
    }
}
