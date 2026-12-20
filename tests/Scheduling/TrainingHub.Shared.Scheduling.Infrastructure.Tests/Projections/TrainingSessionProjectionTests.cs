using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Projections;

/// <summary>
/// <see cref="TrainingSessionProjections"/>, read the two ways the stacks read it: the layered one
/// maps a loaded aggregate, the CQRS one projects the columns.
/// </summary>
/// <remarks>
/// Both must tell a trainer the same thing about where their session stands on enrollment: the
/// seats taken, whether anybody ever enrolled, whether the minimum was settled, and whether the
/// session is kept for its participants.
/// </remarks>
public sealed class TrainingSessionProjectionTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// A draft has taken no seat, and nothing has happened to its enrollment yet.
    /// </summary>
    [Fact]
    public async Task ADraft_ReadsNoSeatTaken_AndNothingSettled()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = Planned(calendar);
        await StoreAsync(calendar, session);

        var read = await ReadBothWaysAsync(session.Id);

        read.Should().AllSatisfy(dto =>
        {
            dto.OnsiteSeatsTaken.Should().Be(0);
            dto.RemoteSeatsTaken.Should().Be(0);
            dto.HasEverHadAnEnrollment.Should().BeFalse();
            dto.EnrollmentSettled.Should().BeFalse();
            dto.KeptForItsParticipants.Should().BeFalse();
            dto.Cancellation.Should().BeNull();
        });
    }

    /// <summary>
    /// A session that reached its minimum when its enrollment closed reads its seats per kind,
    /// that enrollment has begun, and that it was settled, while it stays published.
    /// </summary>
    [Fact]
    public async Task ASessionSettledAtItsMinimum_ReadsItsSeatsAndItsVerdict()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = Planned(calendar, publish: true);
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        session.ReserveSeat(DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        session.ReleaseSeat(DeliveryChoice.Onsite, [], Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, Moments.Now.AddDays(21))
            .ShouldBeSuccess();
        await StoreAsync(calendar, session);

        var read = await ReadBothWaysAsync(session.Id);

        read.Should().AllSatisfy(dto =>
        {
            dto.Status.Should().Be(TrainingSessionStatus.Published.Name);
            dto.OnsiteSeatsTaken.Should().Be(1);
            dto.RemoteSeatsTaken.Should().Be(1);
            dto.HasEverHadAnEnrollment.Should().BeTrue();
            dto.EnrollmentSettled.Should().BeTrue("two seats are taken, and two were needed");
            dto.KeptForItsParticipants.Should().BeFalse();
        });
    }

    /// <summary>
    /// A session whose training was withdrawn while somebody held a seat reads that it is kept for
    /// its participants.
    /// </summary>
    [Fact]
    public async Task ASessionKeptForItsParticipants_ReadsSo()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = Planned(calendar, publish: true);
        session.ReserveSeat(DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Reversible, Moments.Now)
            .ShouldBeSuccess();
        await StoreAsync(calendar, session);

        var read = await ReadBothWaysAsync(session.Id);

        read.Should().AllSatisfy(dto =>
        {
            dto.RemoteSeatsTaken.Should().Be(1);
            dto.KeptForItsParticipants.Should().BeTrue();
            dto.EnrollmentSettled.Should().BeFalse("its enrollment has not closed yet");
        });
    }

    /// <summary>
    /// A canceled session reads why and when, whether the system canceled it, and the trainer's
    /// note; one that is not canceled reads no cancellation at all.
    /// </summary>
    [Fact]
    public async Task ACanceledSession_ReadsWhy()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = Planned(calendar, publish: true);
        var note = CancellationNote.Create("Taken ill.").ShouldBeSuccess();
        TrainingSessionPlanningDomainService.Cancel(
                session,
                calendar,
                SessionCancellation.Create(CancellationCause.TrainerUnavailable.Name, Cancellations.Trainer, Moments.Now, note)
                    .ShouldBeSuccess())
            .ShouldBeSuccess();
        await StoreAsync(calendar, session);

        var read = await ReadBothWaysAsync(session.Id);

        read.Should().AllSatisfy(dto =>
        {
            dto.Status.Should().Be(TrainingSessionStatus.Canceled.Name);
            dto.Cancellation.Should().NotBeNull();
            dto.Cancellation.Cause.Should().Be("TrainerUnavailable");
            dto.Cancellation.CanceledAt.Should().Be(Moments.Now);
            dto.Cancellation.ByTheSystem.Should().BeFalse();
            dto.Cancellation.Note.Should().Be("Taken ill.");
        });
    }

    /// <summary>
    /// A rescheduled occurrence reads its history of moves, its note included, the same way both
    /// stacks read it.
    /// </summary>
    [Fact]
    public async Task ARescheduledOccurrence_ReadsItsHistory()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = Planned(calendar, publish: true);
        var occurrenceId = session.OnlyOccurrenceId();
        var previous = session.Occurrences.Single().Schedule;
        var moved = Moments.ScheduleIn(days: 32);
        var note = RescheduleNote.Create("The venue moved the date.").ShouldBeSuccess();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar, occurrenceId, moved, RescheduleReason.Planned, Cancellations.Trainer, Moments.Now, note)
            .ShouldBeSuccess();
        await StoreAsync(calendar, session);

        var read = await ReadBothWaysAsync(session.Id);

        read.Should().AllSatisfy(dto =>
        {
            var occurrence = dto.Occurrences.Should().ContainSingle().Subject;
            occurrence.StartsAt.Should().Be(moved.StartsAt);
            var reschedule = occurrence.Reschedules.Should().ContainSingle().Subject;
            reschedule.PreviousStartsAt.Should().Be(previous.StartsAt);
            reschedule.PreviousEndsAt.Should().Be(previous.EndsAt);
            reschedule.StartsAt.Should().Be(moved.StartsAt);
            reschedule.EndsAt.Should().Be(moved.EndsAt);
            reschedule.Reason.Should().Be("Planned");
            reschedule.RescheduledAt.Should().Be(Moments.Now);
            reschedule.Note.Should().Be("The venue moved the date.");
        });
    }

    private static TrainingSession Planned(TrainerCalendar calendar, bool publish = false)
    {
        var session = TrainingSession.CreateDraft(TrainingSessionId.Generate(), TrainingId.Generate(), calendar.Id, null);
        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 30), Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Hybrid(), Moments.Now).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(Moments.OpenEnrollment(), Moments.Now).ShouldBeSuccess();
        session.ChangeMinimumParticipants(MinimumParticipants.Create(2).ShouldBeSuccess()).ShouldBeSuccess();
        session.ChangePrice(Prices.Standard).ShouldBeSuccess();

        if (publish)
        {
            session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        }

        return session;
    }

    private async Task StoreAsync(TrainerCalendar calendar, TrainingSession session)
    {
        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    // The layered stack's read, then the CQRS stack's, from two sessions of their own.
    private async Task<Application.Dtos.TrainingSessions.TrainingSessionDto[]> ReadBothWaysAsync(TrainingSessionId id)
    {
        await using var loading = _store.OpenSession();
        var mapped = (await new TrainingSessionRepository(loading).GetByIdAsync(id))!.ToDto();

        await using var projecting = _store.OpenSession();
        var projected = await projecting.TrainingSessions
            .AsNoTracking()
            .Where(session => session.Id == id)
            .Select(TrainingSessionProjections.ToDtoExpression)
            .SingleAsync();

        return [mapped, projected];
    }
}
