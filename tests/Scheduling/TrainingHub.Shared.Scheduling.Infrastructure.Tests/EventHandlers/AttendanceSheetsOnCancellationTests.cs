using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Infrastructure.Outbox;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Interceptors;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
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
/// A canceled session opens, in the save that canceled it, the sheet of each day it had already
/// held, so that the day keeps an outcome (ADR 0145), and announces an interrupted day through the
/// cancellation notice alone (NOT-28).
/// </summary>
public sealed class AttendanceSheetsOnCancellationTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// A session canceled between its two days gets the sheet of the day it held, with whoever held
    /// a seat, open and without an outcome, and none for the day it never held.
    /// </summary>
    [Fact]
    public async Task OnlyTheDayHeldBeforeTheCancellation_GetsItsSheet_WithItsRoster()
    {
        var (calendar, session, enrollment) = await StoreATwoDaySessionAsync();
        var held = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).First();
        var notHeld = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).Last();

        await CancelAsync(session.Id, calendar.Id, held.Schedule.EndsAt.AddHours(1));

        var sheet = (await ReadSheetAsync(held.Id))!;
        sheet.Outcome.Should().BeNull("the worker presumes it once the delay has passed");
        sheet.Entries.Select(entry => entry.EnrollmentId).Should().Equal(enrollment.Id);
        (await ReadSheetAsync(notHeld.Id)).Should().BeNull("the cancellation came before that day");
    }

    /// <summary>
    /// A session canceled before its first day was never held and gets no sheet.
    /// </summary>
    [Fact]
    public async Task ASessionCanceledBeforeItStarts_GetsNoSheet()
    {
        var (calendar, session, _) = await StoreATwoDaySessionAsync();

        await CancelAsync(session.Id, calendar.Id, Moments.Now.AddDays(1));

        foreach (var day in session.Occurrences)
        {
            (await ReadSheetAsync(day.Id)).Should().BeNull();
        }
    }

    /// <summary>
    /// A day whose trainer already opened its sheet while it was under way keeps that sheet, and the
    /// cancellation of the session does not open a second one.
    /// </summary>
    [Fact]
    public async Task ADayWhoseSheetWasAlreadyOpened_KeepsIt_WhenTheSessionIsCanceled()
    {
        var (calendar, session, enrollment) = await StoreATwoDaySessionAsync();
        var held = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).First();
        var during = held.Schedule.StartsAt.AddHours(1);
        var opened = AttendanceSheet.Open(session, held.Id, [enrollment], during).ShouldBeSuccess();
        opened.RecordMark(enrollment.Id, AttendanceMark.Late, UserId.Generate(), during).ShouldBeSuccess();

        await using (var context = _store.OpenSession())
        {
            new AttendanceSheetRepository(context).Add(opened);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await CancelAsync(session.Id, calendar.Id, held.Schedule.EndsAt.AddHours(1));

        var sheet = (await ReadSheetAsync(held.Id))!;
        sheet.Id.Should().Be(opened.Id, "the sheet the trainer opened is the day's only one");
        sheet.Entries.Single().Mark.Should().Be(AttendanceMark.Late);
    }

    /// <summary>
    /// Cancellation records the same interruption with or without a sheet and preserves earlier marks.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelDuringADay_RecordsTheInterruption_WhateverTheTrainerAlreadyMarked(bool opened)
    {
        var (calendar, session, enrollment) = await StoreATwoDaySessionAsync();
        var day = session.Occurrences.MinBy(candidate => candidate.Schedule.StartsAt)!;
        var start = day.Schedule.StartsAt;
        var canceledAt = start.AddMinutes(15);
        if (opened)
        {
            var existing = AttendanceSheet.Open(session, day.Id, [enrollment], start).ShouldBeSuccess();
            existing.RecordMark(enrollment.Id, AttendanceMark.Present, UserId.Generate(), start).ShouldBeSuccess();
            await using var context = _store.OpenSession();
            new AttendanceSheetRepository(context).Add(existing);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await CancelAsync(session.Id, calendar.Id, canceledAt);

        var sheet = (await ReadSheetAsync(day.Id))!;
        sheet.Should().NotBeNull();
        sheet.Outcome.Should().NotBeNull();
        sheet.Outcome!.Kind.Should().Be("Interrupted");
        sheet.Outcome.RecordedAt.Should().Be(canceledAt);
        sheet.Outcome.SaysTheOccurrenceWasGiven.Should().BeFalse();
        sheet.Entries.Single().Mark.Should().Be(opened ? AttendanceMark.Present : AttendanceMark.NotRecorded);
        sheet.Close(day.Schedule.EndsAt).ShouldContainError(AttendanceSheetErrorCodes.AlreadyHasOutcome);
        sheet.PresumeGiven(day.Schedule.EndsAt.AddDays(7)).ShouldContainError(AttendanceSheetErrorCodes.AlreadyHasOutcome);

        await using var read = _store.OpenSession();
        (await new AttendanceSheetRepository(read).GetWithoutOutcomeEndedBeforeAsync(day.Schedule.EndsAt, 10))
            .Should().BeEmpty();
    }

    /// <summary>
    /// A cancellation that cuts an occurrence short stages the one cancellation fact behind the usual
    /// participant notice, and declaring the minutes taught afterwards stages nothing more: an
    /// interruption has no notice of its own (NOT-28).
    /// </summary>
    [Fact]
    public async Task ACancellationDuringAnOccurrence_StagesOnlyTheCancellationNotice()
    {
        var (calendar, session, _) = await StoreATwoDaySessionAsync();
        var day = session.Occurrences.MinBy(candidate => candidate.Schedule.StartsAt)!;
        var canceledAt = day.Schedule.StartsAt.AddMinutes(90);

        var raised = await CancelAsync(session.Id, calendar.Id, canceledAt);

        raised.Should().ContainSingle(domainEvent => domainEvent is TrainingSessionCanceledDomainEvent);
        raised.Should().NotContain(domainEvent => domainEvent is TrainingOccurrenceRescheduledDomainEvent
            || domainEvent is TrainerReplacementChangedDomainEvent, "the interruption is announced by the cancellation alone");
        (await ReadSheetAsync(day.Id))!.Outcome!.Kind.Should().Be(OccurrenceOutcome.InterruptedName);
        var staged = await ReadOutboxAsync();
        staged.Should().ContainSingle("the cancellation is the only fact the interruption stages")
            .Which.Name.Should().Be("TrainingSessionCanceled");
        staged.Single().Payload.Should().Contain(session.Id.Value.ToString());

        var dispatched = new RecordingDispatcher();
        await using (var context = _store.OpenSession(new DomainEventInterceptor(dispatched)))
        {
            var sheets = new AttendanceSheetRepository(context);
            var canceled = (await new TrainingSessionRepository(context).GetByIdAsync(session.Id))!;
            var sheet = (await sheets.GetByOccurrenceAsync(day.Id))!;
            sheet.DeclareTaughtMinutes(canceled, 75, UserId.Generate(), canceledAt.AddHours(1)).ShouldBeSuccess();
            sheets.Update(sheet);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        (await ReadSheetAsync(day.Id))!.Outcome!.TaughtMinutes.Should().Be(75, "the declaration was saved");
        dispatched.Events.Should().BeEmpty("declaring the minutes taught raises nothing a notice could follow");
        (await ReadOutboxAsync()).Select(message => message.Id)
            .Should().BeEquivalentTo(staged.Select(message => message.Id), "the declaration stages no fact");
    }

    private async Task<(TrainerCalendar Calendar, TrainingSession Session, Enrollment Enrollment)> StoreATwoDaySessionAsync()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = TrainingSession.CreateDraft(TrainingSessionId.Generate(), TrainingId.Generate(), calendar.Id, null);

        foreach (var days in new[] { 30, 31 })
        {
            TrainingSessionPlanningDomainService.PlanOccurrence(
                    session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days), Moments.Now)
                .ShouldBeSuccess();
        }

        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Onsite(), Moments.Now).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(Moments.OpenEnrollment(), Moments.Now).ShouldBeSuccess();
        session.ChangeMinimumParticipants(MinimumParticipants.Create(2).ShouldBeSuccess()).ShouldBeSuccess();
        session.ChangePrice(Prices.Standard).ShouldBeSuccess();
        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        var enrollment = PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));

        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        new EnrollmentRepository(context).Add(enrollment);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        return (calendar, session, enrollment);
    }

    private async Task<IReadOnlyList<IDomainEvent>> CancelAsync(TrainingSessionId sessionId, TrainerId trainerId, DateTimeOffset at)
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

        return dispatcher.Dispatched;
    }

    private async Task<IReadOnlyList<OutboxMessage>> ReadOutboxAsync()
    {
        await using var context = _store.OpenSession();

        return await context.Set<OutboxMessage>().AsNoTracking().ToListAsync();
    }

    private async Task<AttendanceSheet?> ReadSheetAsync(TrainingOccurrenceId day)
    {
        await using var context = _store.OpenSession();

        return await new AttendanceSheetRepository(context).GetByOccurrenceAsync(day);
    }

    /// <summary>
    /// The reactions under test, dispatched the way the hosts dispatch them: before the save, over
    /// the context being saved.
    /// </summary>
    private sealed class CancellationDispatcher : IDomainEventDispatcher
    {
        public SchedulingDbContext Context { get; set; } = null!;

        public List<IDomainEvent> Dispatched { get; } = [];

        public async Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
        {
            Dispatched.AddRange(domainEvents);
            var handler = new OpenSheetsForBegunOccurrencesWhenTrainingSessionCanceledDomainEventHandler(
                new TrainingSessionRepository(Context), new EnrollmentRepository(Context), new AttendanceSheetRepository(Context));
            var publisher = new PublishIntegrationEventWhenTrainingSessionCanceledDomainEventHandler(
                new OutboxIntegrationEventPublisher<ISchedulingUnitOfWork>(new OutboxSession(Context), TimeProvider.System));

            foreach (var canceled in domainEvents.OfType<TrainingSessionCanceledDomainEvent>())
            {
                await handler.Handle(canceled, cancellationToken);
                await publisher.Handle(canceled, cancellationToken);
            }
        }
    }

    /// <summary>Keeps every domain event a save dispatches, and reacts to none.</summary>
    private sealed class RecordingDispatcher : IDomainEventDispatcher
    {
        public List<IDomainEvent> Events { get; } = [];

        public Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
        {
            Events.AddRange(domainEvents);

            return Task.CompletedTask;
        }
    }
}
