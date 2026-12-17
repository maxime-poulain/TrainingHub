using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// What only a SQL Server can say about Scheduling's persistence: where the migrations put the
/// model, what the server itself writes, and who loses a race.
/// </summary>
/// <remarks>
/// The mapping's round trips are proven over SQLite, in the unit suite beside this one. These
/// facts are the ones SQLite has no answer to — it has no schema, no <c>rowversion</c> and no
/// <c>datetimeoffset</c> — and every one of them goes through the services the module registers.
/// </remarks>
public sealed class SchedulingPersistenceTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    /// <summary>
    /// The migrations put every table in the <c>scheduling</c> schema and record themselves there,
    /// in a history table no other context shares (ADR 0114), the outbox's two (ADR 0132) and the
    /// reminder ledger (ADR 0140) included.
    /// </summary>
    [Fact]
    public async Task TheMigrations_PutTheTablesAndTheirOwnHistoryInTheSchedulingSchema()
    {
        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();

        var tables = await context.Database
            .SqlQuery<string>($"SELECT TABLE_SCHEMA + '.' + TABLE_NAME AS [Value] FROM INFORMATION_SCHEMA.TABLES")
            .ToListAsync();

        tables.Should().BeEquivalentTo(
            "scheduling.TrainingSession",
            "scheduling.TrainingOccurrence",
            "scheduling.TrainerCalendar",
            "scheduling.Enrollment",
            "scheduling.OutboxMessage",
            "scheduling.OutboxMessageConsumer",
            "scheduling.OccurrenceReminder",
            "scheduling.__EFMigrationsHistory");
    }

    /// <summary>
    /// A session comes back from SQL Server as it was written, with what the server and the
    /// interceptor added: a row version and a creation date.
    /// </summary>
    [Fact]
    public async Task ASession_ComesBackFromSqlServerAsItWasWritten()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        var occurrenceId = session.OnlyOccurrenceId();
        var movedTo = Moments.ScheduleIn(days: 40);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session, calendar, occurrenceId, movedTo, RescheduleReason.Unforeseen, UserId.Generate(), Moments.Now)
            .ShouldBeSuccess();
        await AddAsync(session);

        var stored = await ReadAsync(session.Id);

        stored.Status.Should().Be(TrainingSessionStatus.Published);
        stored.Delivery.Should().Be(session.Delivery);
        stored.EnrollmentPeriod.Should().Be(
            session.EnrollmentPeriod,
            "a datetimeoffset(7) column keeps an instant to the tick, offset included");
        stored.Occupancy.Should().Be(session.Occupancy);
        stored.EnrollmentHasBegun.Should().BeTrue();
        stored.RowVersion.Should().NotBeEmpty("SQL Server writes the row version on the insert");
        stored.CreatedOn.Should().NotBe(default, "the audit interceptor stamps what this context saves");

        var occurrence = stored.Occurrences.Should().ContainSingle().Which;
        occurrence.Id.Should().Be(occurrenceId);
        occurrence.Schedule.Should().Be(movedTo);
        occurrence.Reschedules.Should().ContainSingle()
            .Which.Reason.Should().Be(RescheduleReason.Unforeseen);
    }

    /// <summary>
    /// Two writers read the same session; the second to commit is refused, even though the two
    /// changed different rows of the aggregate.
    /// </summary>
    [Fact]
    public async Task TwoWritersOfOneSession_TheSecondLosesTheRace()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        await AddAsync(session);

        await using var first = database.OpenScope();
        await using var second = database.OpenScope();
        var firstRepository = first.ServiceProvider.GetRequiredService<ITrainingSessionRepository>();
        var secondRepository = second.ServiceProvider.GetRequiredService<ITrainingSessionRepository>();
        var readByFirst = (await firstRepository.GetByIdAsync(session.Id))!;
        var readBySecond = (await secondRepository.GetByIdAsync(session.Id))!;

        // The first moves the occurrence, the second changes the session itself: no row is
        // written by both, and only the session's version can tell they collided.
        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                readByFirst, calendar, readByFirst.OnlyOccurrenceId(), Moments.ScheduleIn(days: 35), Moments.Now)
            .ShouldBeSuccess();
        firstRepository.Update(readByFirst);
        await first.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

        readBySecond.ChangeMinimumParticipants(MinimumParticipants.Create(3).ShouldBeSuccess()).ShouldBeSuccess();
        secondRepository.Update(readBySecond);
        var commit = () => second.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

        await commit.Should().ThrowAsync<ConcurrencyConflictException>();
    }

    /// <summary>
    /// Two reservations read the same calendar; the second to commit is refused, which is what
    /// keeps two overlapping commitments from both being accepted.
    /// </summary>
    [Fact]
    public async Task TwoReservationsOfOneCalendar_TheSecondLosesTheRace()
    {
        var trainer = TrainerId.Generate();
        await AddAsync(TrainerCalendar.OpenFor(trainer));

        await using var first = database.OpenScope();
        await using var second = database.OpenScope();
        var firstRepository = first.ServiceProvider.GetRequiredService<ITrainerCalendarRepository>();
        var secondRepository = second.ServiceProvider.GetRequiredService<ITrainerCalendarRepository>();
        var readByFirst = (await firstRepository.GetByTrainerIdAsync(trainer))!;
        var readBySecond = (await secondRepository.GetByTrainerIdAsync(trainer))!;

        // The same hours, planned twice: each calendar in memory accepts, having seen nothing of
        // the other.
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                Sessions.DraftFor(readByFirst).Session, readByFirst, TrainingOccurrenceId.Generate(),
                Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldBeSuccess();
        firstRepository.Update(readByFirst);
        await first.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                Sessions.DraftFor(readBySecond).Session, readBySecond, TrainingOccurrenceId.Generate(),
                Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldBeSuccess();
        secondRepository.Update(readBySecond);
        var commit = () => second.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

        await commit.Should().ThrowAsync<ConcurrencyConflictException>();
    }

    /// <summary>
    /// A trainer has one calendar: a second one opened for the same trainer is refused by the
    /// key, as the violation the application layer knows how to answer.
    /// </summary>
    [Fact]
    public async Task ASecondCalendarForOneTrainer_IsRefusedAsAUniquenessViolation()
    {
        var trainer = TrainerId.Generate();
        await AddAsync(TrainerCalendar.OpenFor(trainer));

        var second = () => AddAsync(TrainerCalendar.OpenFor(trainer));

        await second.Should().ThrowAsync<UniqueConstraintViolationException>();
    }

    private async Task AddAsync(TrainingSession session)
    {
        await using var scope = database.OpenScope();
        scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().Add(session);
        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
    }

    private async Task AddAsync(TrainerCalendar calendar)
    {
        await using var scope = database.OpenScope();
        scope.ServiceProvider.GetRequiredService<ITrainerCalendarRepository>().Add(calendar);
        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
    }

    private async Task<TrainingSession> ReadAsync(TrainingSessionId id)
    {
        await using var scope = database.OpenScope();

        return (await scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().GetByIdAsync(id))!;
    }
}
