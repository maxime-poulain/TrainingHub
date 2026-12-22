using AwesomeAssertions;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Interceptors;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Application.Settlements;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Settlements;

/// <summary>
/// <see cref="AttendanceSettlement"/> against the real repositories, judged on what a second
/// session reads back (ADR 0145).
/// </summary>
/// <remarks>
/// Unless otherwise stated, sessions have one day, starting thirty days after <see cref="Moments.Now"/> and
/// lasting three hours, so the day ends at <see cref="TheDayEnds"/> and may be presumed given seven
/// days later.
/// </remarks>
public sealed class AttendanceSettlementTests : IAsyncLifetime
{
    private static readonly DateTimeOffset TheDayEnds = Moments.Now.AddDays(30).AddHours(3);
    private static readonly DateTimeOffset Presumable = TheDayEnds + AttendanceSheet.PresumptionDelay;

    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// A day nobody attested is presumed given once seven days have passed, and the session whose
    /// every day has an outcome is completed in the same pass.
    /// </summary>
    [Fact]
    public async Task ADayNobodyAttested_IsPresumedGivenAfterSevenDays_AndTheSessionIsCompleted()
    {
        var (session, enrollment) = await StoreASessionAsync();
        var day = session.Occurrences.Single();

        (await SettleAsync(Presumable)).Should().Be(1);

        var sheet = (await ReadSheetAsync(day.Id))!;
        sheet.Outcome!.Kind.Should().Be(OccurrenceOutcome.PresumedGivenName);
        sheet.Outcome.RecordedAt.Should().Be(Presumable);
        sheet.Entries.Should().ContainSingle().Which.EnrollmentId.Should().Be(enrollment.Id);
        (await ReadSessionAsync(session.Id))!.Status.Should().Be(TrainingSessionStatus.Completed);
    }

    /// <summary>
    /// ENR-88. The save that completes a session deletes the practical needs its participants shared,
    /// although their enrollments stay confirmed, and opens the survey that asks for their opinion (ENR-95).
    /// A day still without an outcome keeps the needs and asks nothing.
    /// </summary>
    /// <param name="due">Whether the last day's outcome is due.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CompletingTheSession_DeletesItsAccommodationRequests(bool due)
    {
        var (session, enrollment) = await StoreASessionAsync();
        await using (var context = _store.OpenSession())
        {
            var repository = new EnrollmentRepository(context);
            var asking = (await repository.GetByIdAsync(enrollment.Id))!;
            Accommodations.Ask(session, asking).ShouldBeSuccess();
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        var dispatcher = new CompletionDispatcher();
        await using (var context = _store.OpenSession(new DomainEventInterceptor(dispatcher)))
        {
            dispatcher.Enrollments = new EnrollmentRepository(context);
            await new AttendanceSettlement(new TrainingSessionRepository(context), dispatcher.Enrollments,
                    new AttendanceSheetRepository(context), new FeedbackSurveyRepository(context), new MakeUpRepository(context),
                    new SchedulingUnitOfWork(context), new FixedClock(due ? Presumable : Presumable.AddMinutes(-1)))
                .SettleDueAsync(50);
        }

        (await ReadSessionAsync(session.Id))!.Status.Should()
            .Be(due ? TrainingSessionStatus.Completed : TrainingSessionStatus.Published);
        await using var read = _store.OpenSession();
        var stored = (await new EnrollmentRepository(read).GetByIdAsync(enrollment.Id))!;
        stored.Status.Should().Be(EnrollmentStatus.Confirmed);
        (stored.AccommodationRequest is null).Should().Be(due);
        read.FeedbackSurveys.AsEnumerable().Any(survey => survey.TrainingSessionId == session.Id).Should().Be(due);
    }

    /// <summary>
    /// Before the delay has passed nothing is due, and the session stays published.
    /// </summary>
    [Fact]
    public async Task BeforeTheDelay_NothingIsDue()
    {
        var (session, _) = await StoreASessionAsync();

        (await SettleAsync(Presumable.AddMinutes(-1))).Should().Be(0);

        (await ReadSheetAsync(session.Occurrences.Single().Id)).Should().BeNull("no trainer opened it and no one presumed it yet");
        (await ReadSessionAsync(session.Id))!.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>
    /// A sheet its trainer closed is never presumed, and still completes the session.
    /// </summary>
    [Fact]
    public async Task ASheetItsTrainerClosed_KeepsItsOutcome_AndCompletesTheSession()
    {
        var (session, enrollment) = await StoreASessionAsync();
        var day = session.Occurrences.Single();
        var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], TheDayEnds).ShouldBeSuccess();
        sheet.Close(TheDayEnds).ShouldBeSuccess();
        await AddSheetAsync(sheet);

        await SettleAsync(Presumable);

        (await ReadSheetAsync(day.Id))!.Outcome!.Kind.Should().Be(OccurrenceOutcome.GivenName);
        (await ReadSessionAsync(session.Id))!.Status.Should().Be(TrainingSessionStatus.Completed);
    }

    /// <summary>
    /// A sheet its trainer opened and left without an outcome is presumed, keeping the marks.
    /// </summary>
    [Fact]
    public async Task AnOpenSheet_IsPresumed_AndKeepsItsMarks()
    {
        var (session, enrollment) = await StoreASessionAsync();
        var day = session.Occurrences.Single();
        var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], TheDayEnds).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Absent, UserId.Generate(), TheDayEnds).ShouldBeSuccess();
        await AddSheetAsync(sheet);

        await SettleAsync(Presumable);

        var read = (await ReadSheetAsync(day.Id))!;
        read.Outcome!.Kind.Should().Be(OccurrenceOutcome.PresumedGivenName);
        read.Entries.Single().Mark.Should().Be(AttendanceMark.Absent);
    }

    /// <summary>
    /// Once settled, nothing comes back.
    /// </summary>
    [Fact]
    public async Task OnceSettled_NothingComesBack()
    {
        await StoreASessionAsync();

        (await SettleAsync(Presumable)).Should().Be(1);
        (await SettleAsync(Presumable.AddDays(1))).Should().Be(0);
    }

    /// <summary>
    /// A historical cancellation left no sheet. Repeated settlement cannot establish delivery
    /// or entitlement to a full refund from the missing record.
    /// </summary>
    [Fact]
    public async Task ACanceledSessionWithoutASheet_StaysUnsettledAfterSevenDays()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = PublishedSessions.Enroll(session, UserId.Generate());
        var first = session.Occurrences.MinBy(day => day.FirstStart)!;
        var end = first.Schedule.EndsAt;
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(end)).ShouldBeSuccess();
        EnrollmentDomainService.CancelWithItsSession(session, enrollment).ShouldBeSuccess();

        // Persist a historical cancellation without dispatching the current cancellation handler.
        await using (var context = _store.OpenSession())
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(session);
            new EnrollmentRepository(context).Add(enrollment);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        (await SettleAsync(end + AttendanceSheet.PresumptionDelay)).Should().Be(0);
        (await SettleAsync(end.AddDays(30))).Should().Be(0);

        await using var read = _store.OpenSession();
        (await new AttendanceSheetRepository(read).GetBySessionAsync(session.Id)).Should().BeEmpty();
        (await ReadSessionAsync(session.Id))!.Status.Should().Be(TrainingSessionStatus.Canceled);
        var refunds = await new EnrollmentRefundQuery(read).GetByEnrollmentIdsAsync([enrollment.Id.Value]);
        var refund = refunds[enrollment.Id.Value];
        refund.RefundPending.Should().BeTrue();
        refund.FullRefundDue.Should().BeNull();
        refund.PartialRefundDue.Should().BeNull();
    }

    /// <summary>Even when no instruction was delivered, the session reaches administrative completion once.</summary>
    [Fact]
    public async Task EveryOccurrenceNotGiven_StillCompletesTheSessionOnce()
    {
        var (session, enrollment) = await StoreASessionAsync();
        var day = session.Occurrences.Single();
        var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], TheDayEnds).ShouldBeSuccess();
        sheet.DeclareNotGiven(NotGivenCause.Other, null, TheDayEnds).ShouldBeSuccess();
        await AddSheetAsync(sheet);

        (await ReadSessionAsync(session.Id))!.Status.Should().Be(TrainingSessionStatus.Published);
        await SettleAsync(TheDayEnds);

        (await ReadSessionAsync(session.Id))!.Status.Should().Be(TrainingSessionStatus.Completed);
        (await ReadSheetAsync(day.Id))!.Outcome!.Kind.Should().Be(OccurrenceOutcome.NotGivenName);
        (await SettleAsync(Presumable)).Should().Be(0);
    }

    /// <summary>
    /// A draft is left alone, whatever the date.
    /// </summary>
    [Fact]
    public async Task ADraft_IsLeftAlone()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var draft = TrainingSession.CreateDraft(TrainingSessionId.Generate(), TrainingId.Generate(), calendar.Id, null);
        TrainingSessionPlanningDomainService.PlanOccurrence(
                draft, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(30), Moments.Now)
            .ShouldBeSuccess();
        await using (var context = _store.OpenSession())
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(draft);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        (await SettleAsync(Presumable.AddDays(10))).Should().Be(0);
        (await ReadSessionAsync(draft.Id))!.Status.Should().Be(TrainingSessionStatus.Draft);
    }

    /// <summary>
    /// A batch settles no more than it is asked to.
    /// </summary>
    [Fact]
    public async Task ABatch_SettlesNoMoreThanItIsAskedTo()
    {
        await StoreASessionAsync();
        await StoreASessionAsync();
        await StoreASessionAsync();

        (await SettleAsync(Presumable, batchSize: 2)).Should().Be(2);
        (await SettleAsync(Presumable, batchSize: 2)).Should().Be(1);
        (await SettleAsync(Presumable, batchSize: 2)).Should().Be(0);
    }

    /// <summary>A closed venue is announced once. A later date never turns the lost slot into a taught day.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EarlyPostponement_SurvivesTheOriginalDeadlineWithoutPresumingTeaching(bool announceNewDate)
    {
        var (original, enrolled) = await StoreASessionAsync();
        var day = original.Occurrences.Single();
        var declared = day.Schedule.StartsAt.AddDays(-2);
        await using (var write = _store.OpenSession())
        {
            var sessions = new TrainingSessionRepository(write);
            var calendars = new TrainerCalendarRepository(write);
            var session = (await sessions.GetByIdAsync(original.Id))!;
            var owner = (await calendars.GetByTrainerIdAsync(session.TrainerId))!;
            TrainingSessionPlanningDomainService.PostponeWithoutDate(session, owner, day.Id, declared).ShouldBeSuccess();
            var notice = session.DomainEvents.OfType<TrainerReplacementChangedDomainEvent>().Should().ContainSingle().Which;
            notice.TrainingOccurrenceId.Should().Be(day.Id);
            notice.Outcome.Name.Should().Be("Postponed");
            sessions.Update(session);
            calendars.Update(owner);
            await new SchedulingUnitOfWork(write).SaveChangesAsync();
        }

        (await SettleAsync(day.Schedule.StartsAt)).Should().Be(0);
        (await SettleAsync(Presumable)).Should().Be(0);
        (await ReadSheetAsync(day.Id)).Should().BeNull();
        var next = Moments.ScheduleIn(45);
        await using (var change = _store.OpenSession())
        {
            var sessions = new TrainingSessionRepository(change);
            var calendars = new TrainerCalendarRepository(change);
            var session = (await sessions.GetByIdAsync(original.Id))!;
            var owner = (await calendars.GetByTrainerIdAsync(session.TrainerId))!;
            owner.Commitments.Should().BeEmpty();
            session.Occurrences.Single().PostponedAt.Should().Be(declared);
            if (announceNewDate)
            {
                TrainingSessionPlanningDomainService.RescheduleOccurrence(session, owner, day.Id, next,
                    RescheduleReason.Unforeseen, Cancellations.Trainer, Presumable).ShouldBeSuccess();
                session.DomainEvents.OfType<TrainingOccurrenceRescheduledDomainEvent>().Should().ContainSingle();
            }
            else
            {
                TrainingSessionPlanningDomainService.Cancel(session, owner, Cancellations.ByTheTrainer(Presumable))
                    .ShouldBeSuccess();
                var enrollments = new EnrollmentRepository(change);
                var enrollment = (await enrollments.GetByIdAsync(enrolled.Id))!;
                EnrollmentDomainService.CancelWithItsSession(session, enrollment).ShouldBeSuccess();
                enrollments.Update(enrollment);
            }

            session.DomainEvents.OfType<TrainerReplacementChangedDomainEvent>().Should().BeEmpty();
            sessions.Update(session);
            calendars.Update(owner);
            await new SchedulingUnitOfWork(change).SaveChangesAsync();
        }

        await using var verify = _store.OpenSession();
        if (announceNewDate)
        {
            var scheduled = (await ReadSessionAsync(original.Id))!.Occurrences.Single();
            scheduled.Reschedules.Single().PostponedAt.Should().Be(declared);
            scheduled.InterruptedStart.Should().BeNull();
            scheduled.FirstStart.Should().Be(next.StartsAt);
            var calendar = (await new TrainerCalendarRepository(verify).GetByTrainerIdAsync(original.TrainerId))!;
            calendar.Commitments.Single().Schedule.Should().Be(next);
            (await SettleAsync(next.EndsAt + AttendanceSheet.PresumptionDelay)).Should().Be(1);
            (await ReadSheetAsync(day.Id))!.Schedule.Should().Be(next);
        }

        var refunds = await new EnrollmentRefundQuery(verify).GetByEnrollmentIdsAsync([enrolled.Id.Value]);
        var refund = refunds[enrolled.Id.Value];
        refund.FullRefundDue.Should().Be(announceNewDate ? null : enrolled.AgreedPrice.AmountIncludingVat);
        refund.PartialRefundDue.Should().BeNull();
        refund.RefundPending.Should().BeFalse();
    }

    private async Task<(TrainingSession Session, Enrollment Enrollment)> StoreASessionAsync()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = PublishedSessions.Planned(calendar, days: 30);
        var enrollment = PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));

        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        new EnrollmentRepository(context).Add(enrollment);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        return (session, enrollment);
    }

    private async Task AddSheetAsync(AttendanceSheet sheet)
    {
        await using var context = _store.OpenSession();
        new AttendanceSheetRepository(context).Add(sheet);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<int> SettleAsync(DateTimeOffset now, int batchSize = 50)
    {
        await using var context = _store.OpenSession();

        return await new AttendanceSettlement(
                new TrainingSessionRepository(context),
                new EnrollmentRepository(context),
                new AttendanceSheetRepository(context),
                new FeedbackSurveyRepository(context),
                new MakeUpRepository(context),
                new SchedulingUnitOfWork(context),
                new FixedClock(now))
            .SettleDueAsync(batchSize);
    }

    private async Task<AttendanceSheet?> ReadSheetAsync(TrainingOccurrenceId day)
    {
        await using var context = _store.OpenSession();

        return await new AttendanceSheetRepository(context).GetByOccurrenceAsync(day);
    }

    private async Task<TrainingSession?> ReadSessionAsync(TrainingSessionId id)
    {
        await using var context = _store.OpenSession();

        return await new TrainingSessionRepository(context).GetByIdAsync(id);
    }

    // The reaction under test, before the save and over the context being saved, as in the hosts.
    private sealed class CompletionDispatcher : IDomainEventDispatcher
    {
        public EnrollmentRepository Enrollments { get; set; } = null!;

        public async Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
        {
            var handler = new DeleteAccommodationRequestsWhenTrainingSessionCompletedDomainEventHandler(Enrollments);
            foreach (var completed in domainEvents.OfType<TrainingSessionCompletedDomainEvent>())
            {
                await handler.Handle(completed, cancellationToken);
            }
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
