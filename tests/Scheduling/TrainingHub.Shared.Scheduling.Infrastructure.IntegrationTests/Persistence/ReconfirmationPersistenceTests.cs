using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using TrainingHub.Shared.Scheduling.Application.Reminders;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>Competing workers must commit a single invitation on SQL Server.</summary>
public sealed class ReconfirmationPersistenceTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    /// <summary>Both workers have read the same version before either one commits.</summary>
    [Fact]
    public async Task Reconfirmation_OnlyOneHostCanStageTheInvitation()
    {
        var enrollmentId = await OccurrenceReminderPersistenceTests.AConfirmedSeatAsync(database);
        await using var first = database.OpenScope();
        await using var second = database.OpenScope();
        var now = Moments.Now.AddDays(23);
        var due = second.ServiceProvider.GetRequiredService<IReconfirmationInvitations>();
        var (enrollment, session) = (await due.GetDueAsync(now, 10, CancellationToken.None)).Single();

        var winner = new ReconfirmationInvitations(
            first.ServiceProvider.GetRequiredService<IReconfirmationInvitations>(),
            first.ServiceProvider.GetRequiredService<IIntegrationEventPublisher<ISchedulingUnitOfWork>>(),
            first.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>(),
            new FixedClock(now));
        (await winner.StageDueAsync(10, CancellationToken.None)).Should().Be(1);

        enrollment.Id.Value.Should().Be(enrollmentId);
        enrollment.InviteToReconfirm(session.FirstScheduleId).ShouldBeSuccess();
        await second.ServiceProvider.GetRequiredService<IIntegrationEventPublisher<ISchedulingUnitOfWork>>()
            .PublishAsync(new EnrollmentReconfirmationDueIntegrationEvent(enrollmentId, session.FirstScheduleId.Value));
        var commit = () => second.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        await commit.Should().ThrowAsync<ConcurrencyConflictException>();

        await using var after = database.OpenScope();
        var context = after.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        (await context.Set<OutboxMessage>().CountAsync(message => message.Name == "EnrollmentReconfirmationDue"))
            .Should().Be(1);
        (await after.ServiceProvider.GetRequiredService<IReconfirmationInvitations>()
            .GetDueAsync(now, 10, CancellationToken.None)).Should().BeEmpty();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
