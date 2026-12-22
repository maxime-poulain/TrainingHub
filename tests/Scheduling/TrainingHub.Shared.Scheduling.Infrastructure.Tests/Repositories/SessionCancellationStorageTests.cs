using AwesomeAssertions;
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
/// A session's cancellation, written as one document and read back through the domain's
/// factories, judged on what a second session reads (ADR 0115).
/// </summary>
public sealed class SessionCancellationStorageTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// A trainer's cancellation comes back whole: the cause, the instant, the account and the note.
    /// </summary>
    [Fact]
    public async Task ATrainersCancellation_IsReadBackWhole()
    {
        var note = CancellationNote.Create("The room flooded.").ShouldBeSuccess();
        var cancellation = SessionCancellation.Create(
            CancellationCause.VenueUnavailable, Cancellations.Trainer, Moments.Now, note).ShouldBeSuccess();

        var read = await StoreCanceledAsync(cancellation);

        read.Status.Should().Be(TrainingSessionStatus.Canceled);
        read.Cancellation.Should().Be(cancellation);
    }

    /// <summary>
    /// The system's cancellation comes back as the system's: a cause, an instant, and nobody.
    /// </summary>
    [Fact]
    public async Task TheSystemsCancellation_IsReadBackAsTheSystems()
    {
        var cancellation = SessionCancellation.ByTheSystem(CancellationCause.BelowMinimum, Moments.Now);

        var read = await StoreCanceledAsync(cancellation);

        read.Cancellation.Should().Be(cancellation);
        read.Cancellation.CanceledBy.Should().BeNull();
    }

    /// <summary>The stored TrainingWithdrawn cause still describes a cancellation by the system.</summary>
    [Fact]
    public async Task AnExistingTrainingWithdrawal_RemainsACancellation()
    {
        var (session, calendar) = Sessions.Published();
        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Reversible, Moments.Now)
            .ShouldBeSuccess();
        await StoreAsync(calendar, session);
        const string earlier =
            """{"Cause":"TrainingWithdrawn","CanceledAt":"2027-03-01T08:00:00+00:00","CanceledBy":null,"Note":null}""";
        await _store.ExecuteAsync($"""UPDATE "TrainingSession" SET "Cancellation" = {earlier}""");

        var stored = await ReadAsync(session.Id);

        stored.Status.Should().Be(TrainingSessionStatus.Canceled);
        stored.Cancellation.Should().Be(SessionCancellation.ByTheSystem(CancellationCause.TrainingWithdrawn, Moments.Now));
    }

    /// <summary>
    /// A session that is not canceled holds no cancellation.
    /// </summary>
    [Fact]
    public async Task ASessionNotCanceled_HoldsNone()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var (session, _) = Sessions.DraftFor(calendar);
        await StoreAsync(calendar, session);

        (await ReadAsync(session.Id)).Cancellation.Should().BeNull();
    }

    /// <summary>
    /// A class called off alone comes back with everything it went through: its moves in time and
    /// place, its postponement and why it was called off (CAN-07, SES-29).
    /// </summary>
    [Fact]
    public async Task ACanceledClass_IsReadBackWithItsWholeHistory()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var day = session.Occurrences.First();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, day.Id, Moments.ScheduleIn(40),
            RescheduleReason.Unforeseen, Cancellations.Trainer, Moments.Now).ShouldBeSuccess();
        foreach (var street in new[] { "Rue Haute 3", "Rue Basse 4" })
        {
            TrainingSessionPlanningDomainService.ChangeVenue(session, calendar, day.Id, Deliveries.Elsewhere(street: street, room: "B12"),
                Deliveries.BurstPipe(), Cancellations.Trainer, Moments.Now).ShouldBeSuccess();
        }

        await StoreAsync(calendar, session);
        var moved = (await ReadAsync(session.Id)).Occurrences.Single(item => item.Id == day.Id);
        moved.VenueChanges.Should().Equal(day.VenueChanges);
        moved.ReplacementVenue!.Location.Address.Street.Should().Be("Rue Basse 4");
        await using (var context = _store.OpenSession())
        {
            var stored = (await new TrainingSessionRepository(context).GetByIdAsync(session.Id))!;
            var storedCalendar = (await new TrainerCalendarRepository(context).GetByTrainerIdAsync(session.TrainerId))!;
            TrainingSessionPlanningDomainService.PostponeWithoutDate(stored, storedCalendar, day.Id, Moments.Now).ShouldBeSuccess();
            TrainingSessionPlanningDomainService.CancelOccurrence(
                stored, storedCalendar, day.Id, Cancellations.ByTheTrainer(Moments.Now), []).ShouldBeSuccess();
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        var read = await ReadAsync(session.Id);

        read.Occurrences.Should().ContainSingle();
        var canceled = read.CanceledOccurrences.Should().ContainSingle().Which;
        canceled.TrainingOccurrenceId.Should().Be(day.Id);
        canceled.Schedule.Should().Be(Moments.ScheduleIn(40));
        canceled.Cancellation.Should().Be(Cancellations.ByTheTrainer(Moments.Now));
        canceled.PostponedAt.Should().Be(Moments.Now);
        canceled.Reschedules.Should().Equal(day.Reschedules);
        canceled.VenueChanges.Should().Equal(day.VenueChanges);
    }

    /// <summary>A stored history the domain would refuse fails the read and names its column.</summary>
    [Fact]
    public async Task ARefusedHistoryOfAClass_FailsTheReadAndNamesItsColumn()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.ToArray();
        TrainingSessionPlanningDomainService.ChangeVenue(session, calendar, days[0].Id, Deliveries.Elsewhere(),
            Deliveries.BurstPipe(), Cancellations.Trainer, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.CancelOccurrence(
            session, calendar, days[1].Id, Cancellations.ByTheTrainer(Moments.Now), []).ShouldBeSuccess();
        await StoreAsync(calendar, session);
        var read = () => ReadAsync(session.Id);

        await _store.ExecuteAsync($"""UPDATE "TrainingOccurrence" SET "VenueChanges" = replace("VenueChanges", 'A pipe burst.', '')""");
        (await read.Should().ThrowAsync<InvalidOperationException>()).WithMessage("The stored VenueChanges is one the domain refuses*");

        await _store.ExecuteAsync($"""UPDATE "TrainingOccurrence" SET "VenueChanges" = '[]'""");
        await _store.ExecuteAsync(
            $"""UPDATE "TrainingSession" SET "CanceledOccurrences" = replace("CanceledOccurrences", '"Cause":"', '"Cause":"Not')""");
        (await read.Should().ThrowAsync<InvalidOperationException>()).WithMessage("The stored CanceledOccurrences is one the domain refuses*");
    }

    private async Task<TrainingSession> StoreCanceledAsync(SessionCancellation cancellation)
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var (session, _) = Sessions.DraftFor(calendar);
        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 30), Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Onsite(), Moments.Now).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(Moments.OpenEnrollment(), Moments.Now).ShouldBeSuccess();
        session.ChangeMinimumParticipants(MinimumParticipants.Create(2).ShouldBeSuccess()).ShouldBeSuccess();
        session.ChangePrice(Prices.Standard).ShouldBeSuccess();
        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.Cancel(session, calendar, cancellation).ShouldBeSuccess();
        await StoreAsync(calendar, session);

        return await ReadAsync(session.Id);
    }

    private async Task StoreAsync(TrainerCalendar calendar, TrainingSession session)
    {
        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<TrainingSession> ReadAsync(TrainingSessionId id)
    {
        await using var context = _store.OpenSession();

        return (await new TrainingSessionRepository(context).GetByIdAsync(id))!;
    }
}
