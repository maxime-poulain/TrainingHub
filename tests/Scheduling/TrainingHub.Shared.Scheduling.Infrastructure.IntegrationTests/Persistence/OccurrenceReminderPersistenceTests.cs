using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using TrainingHub.Shared.Scheduling.Application.Reminders;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// The reminder ledger against a real SQL Server: what is owed is found by the query a host runs,
/// and the host that comes second is refused by the key (ADR 0140).
/// </summary>
/// <remarks>
/// What SQLite cannot say: that the owed set translates to SQL Server, and that the refusal of a
/// second line reaches the worker as the <see cref="UniqueConstraintViolationException"/> it
/// expects from a host that lost the race.
/// </remarks>
public sealed class OccurrenceReminderPersistenceTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private static readonly TimeSpan LeadTime = TimeSpan.FromHours(24);

    // The occurrence the helpers plan starts thirty days after their present.
    private static readonly DateTimeOffset HalfADayBefore = Moments.Now.AddDays(29.5);

    /// <summary>
    /// Two hosts that read the same reminder, stage it once: the first commits its line and its
    /// fact, the second is refused whole.
    /// </summary>
    [Fact]
    public async Task TwoHostsOwedTheSameReminder_TheSecondIsRefused_AndOneFactIsStaged()
    {
        var enrollmentId = await AConfirmedSeatAsync(database);
        await using var first = database.OpenScope();
        await using var second = database.OpenScope();
        var lateLedger = second.ServiceProvider.GetRequiredService<IOccurrenceReminderLedger>();
        var readByTheSecond = await lateLedger.GetDueAsync(HalfADayBefore, HalfADayBefore + LeadTime, 10);

        var stagedByTheFirst = await BatchOf(first).StageDueAsync(LeadTime, 10);

        var reminder = readByTheSecond.Should().ContainSingle().Subject;
        lateLedger.Record(reminder, waived: false, HalfADayBefore);
        await second.ServiceProvider.GetRequiredService<IIntegrationEventPublisher<ISchedulingUnitOfWork>>()
            .PublishAsync(new TrainingOccurrenceReminderDueIntegrationEvent(
                reminder.EnrollmentId,
                reminder.TrainingSessionId,
                reminder.TrainingOccurrenceId,
                reminder.TrainingId,
                reminder.TrainerId,
                reminder.ParticipantId,
                reminder.StartsAt));
        var commit = () => second.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

        reminder.EnrollmentId.Should().Be(enrollmentId);
        stagedByTheFirst.Should().Be(1);
        await commit.Should().ThrowAsync<UniqueConstraintViolationException>("the key refuses a second line for the same reminder");

        await using var after = database.OpenScope();
        var context = after.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        (await context.OccurrenceReminders.CountAsync()).Should().Be(1);
        (await context.Set<OutboxMessage>().CountAsync(message => message.Name == "TrainingOccurrenceReminderDue"))
            .Should().Be(1, "the refused save staged nothing");
        (await BatchOf(after).StageDueAsync(LeadTime, 10)).Should().Be(0, "nothing is owed twice");
    }

    private static OccurrenceReminders BatchOf(AsyncServiceScope scope)
        => new(
            scope.ServiceProvider.GetRequiredService<IOccurrenceReminderLedger>(),
            scope.ServiceProvider.GetRequiredService<IIntegrationEventPublisher<ISchedulingUnitOfWork>>(),
            scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>(),
            new HalfADayBeforeClock());

    internal static async Task<Guid> AConfirmedSeatAsync(SchedulingDatabase database)
    {
        var (session, calendar) = Sessions.Published();
        var enrollment = (await EnrollmentDomainService.EnrollAsync(
                session,
                EnrollmentId.Generate(),
                UserId.Create(Guid.NewGuid()),
                null,
                DeliveryChoice.Onsite,
                new ParticipantVerifications(),
                new EnrollmentQuestions(),
                Moments.Now))
            .ShouldBeSuccess();

        await using var scope = database.OpenScope();
        scope.ServiceProvider.GetRequiredService<ITrainerCalendarRepository>().Add(calendar);
        scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().Add(session);
        scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>().Add(enrollment);
        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

        return enrollment.Id.Value;
    }

    private sealed class HalfADayBeforeClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => HalfADayBefore;
    }
}
