using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>A private database for the waiting lists that ran before a request gave a priority, and the way back (ADR 0213).</summary>
public sealed class WaitingPriorityMigrationTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private const string BeforePriority = "20261223204221_HoldMakeUpPlaces";

    /// <summary>
    /// A running list keeps its members and ranks them by when they asked, and somebody the trainer invited has no rank.
    /// Going back gives up the held seats and the requests of the sessions that are over.
    /// </summary>
    [Fact]
    public async Task ARunningList_RanksItsMembersByWhenTheyAsked()
    {
        var training = TrainingId.Generate();
        var member = UserId.Generate();
        var invited = UserId.Generate();
        var running = await Priorities.WaitedForAsync(training, member);
        var inviting = Priorities.Next(training, opening: Moments.Now);
        inviting.Session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        inviting.Session.InviteAfterClose(invited, DeliveryChoice.Onsite, inviting.Session.EnrollmentPeriod!.ClosesAt).ShouldBeSuccess();
        var canceled = await Priorities.WaitedForAsync(training, UserId.Generate());
        TrainingSessionPlanningDomainService.Cancel(canceled.Session, canceled.Calendar, Cancellations.ByTheTrainer(Moments.Now.AddHours(1))).ShouldBeSuccess();
        var next = Priorities.Next(training);
        await Priorities.ServeAsync(next, Priorities.Start, await Priorities.WaitedForAsync(training, UserId.Generate()));
        next.Session.WaitingEntries.Should().ContainSingle();
        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        context.AddRange(running.Session, inviting.Session, canceled.Session, next.Session);
        await context.SaveChangesAsync();
        var asked = await context.Set<WaitingEntry>().Where(entry => entry.Member == member).Select(entry => entry.CreatedOn).SingleAsync();
        var migrator = context.GetService<IMigrator>();

        await migrator.MigrateAsync(BeforePriority);
        (await context.Database.SqlQuery<Guid>($"SELECT [Member] AS [Value] FROM [scheduling].[WaitingEntry]").ToListAsync())
            .Should().BeEquivalentTo([member.Value, invited.Value]);
        await migrator.MigrateAsync();

        await using var fresh = database.OpenScope();
        var entries = await fresh.ServiceProvider.GetRequiredService<SchedulingDbContext>().Set<WaitingEntry>().AsNoTracking().ToListAsync();
        entries.Should().HaveCount(2).And.OnlyContain(entry => entry.PriorityEndsAt == null && !entry.PrioritySpent);
        entries.Single(entry => entry.Member == member).RequestedAt.Should().Be(new DateTimeOffset(asked, TimeSpan.Zero));
        entries.Single(entry => entry.Member == invited).RequestedAt.Should().BeNull();
    }
}
