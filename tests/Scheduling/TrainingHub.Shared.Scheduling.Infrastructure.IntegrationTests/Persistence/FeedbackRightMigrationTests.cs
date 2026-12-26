using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// A private database for the answers removed while a warning still counted for good, and the way back (ADR 0225).
/// </summary>
public sealed class FeedbackRightMigrationTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private const string BeforeNinetyDays = "20261226062434_ModerateFeedbackComments";

    /// <summary>
    /// AC-ENR-127. The removals already decided are read again in their order, each under the new rules, and nothing
    /// starts on the day of the change. Going back numbers every removal as before.
    /// </summary>
    [Fact]
    public async Task ExistingRemovals_CountFromTheirOwnDecisions()
    {
        // Four in a row: the third suspends and the fourth, during the suspension, costs nothing.
        var suspended = UserId.Generate();
        DateTimeOffset[] inARow = [January(5), January(10), January(20), January(25)];

        // The third at the exact end of the first, so two count.
        var spread = UserId.Generate();
        DateTimeOffset[] apart = [January(1), January(20), January(1).AddDays(90)];

        // The fourth at the exact end of the suspension, so it is the first of a new count.
        var back = UserId.Generate();
        DateTimeOffset[] afterwards = [January(1), January(2), January(3), January(3).AddDays(90)];

        // Cleanup already unlinked these two. One warning still counts, the other ended before the migration runs.
        var unlinked = UserId.Generate();
        var unlinkedAnswer = Surveys.Removed(unlinked, January(7));
        var ended = UserId.Generate();
        var endedAnswer = Surveys.Removed(ended, DateTimeOffset.UtcNow.AddDays(-91));
        var forgotten = Surveys.Removed(UserId.Generate(), January(8));
        forgotten.UnlinkAuthor().ShouldBeSuccess();
        RemovedAnswer[] removals =
        [
            .. inARow.Reverse().Select(at => Surveys.Removed(suspended, at)),
            .. apart.Select(at => Surveys.Removed(spread, at)),
            .. afterwards.Select(at => Surveys.Removed(back, at)),
            unlinkedAnswer,
            endedAnswer,
            forgotten
        ];
        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        context.AddRange(removals);
        await context.SaveChangesAsync();
        var migrator = context.GetService<IMigrator>();

        await migrator.MigrateAsync(BeforeNinetyDays);

        (await context.Database.SqlQuery<int>($"""
            SELECT [WarningNumber] AS [Value] FROM [scheduling].[RemovedAnswer]
            WHERE [Author] = {suspended.Value} ORDER BY [RemovedAt] OFFSET 0 ROWS
            """).ToListAsync()).Should().Equal(1, 2, 3, 4);

        // What cleanup did until now: the enrollment goes and the author stays, for the count of the warnings.
        await context.Database.ExecuteSqlAsync(
            $"""
            UPDATE [scheduling].[RemovedAnswer] SET [EnrollmentId] = NULL
            WHERE [Id] IN ({unlinkedAnswer.Id.Value}, {endedAnswer.Id.Value})
            """);

        await migrator.MigrateAsync();

        await using var fresh = database.OpenScope();
        var rights = await fresh.ServiceProvider.GetRequiredService<SchedulingDbContext>().FeedbackRights.ToListAsync();
        rights.Select(right => right.Id).Should().BeEquivalentTo([suspended, spread, back, unlinked], "an ended warning is not written");
        ShouldCount(suspended, inARow[..3], January(20).AddDays(90));
        ShouldCount(spread, apart[1..], null);
        ShouldCount(back, afterwards[3..], null);
        ShouldCount(unlinked, [January(7)], null);
        var kept = await fresh.ServiceProvider.GetRequiredService<SchedulingDbContext>().RemovedAnswers.ToListAsync();
        kept.Select(answer => answer.Id).Should().BeEquivalentTo(
            removals.Select(answer => answer.Id).Except([unlinkedAnswer.Id]),
            "an active warning would lead from this answer to its author");
        kept.Where(answer => answer.Author is null).Select(answer => answer.Id)
            .Should().BeEquivalentTo([endedAnswer.Id, forgotten.Id], "a link that is broken names nobody any more");

        void ShouldCount(UserId member, DateTimeOffset[] decidedAt, DateTimeOffset? suspendedUntil)
        {
            var right = rights.Single(stored => stored.Id == member);
            var warnings = FeedbackRight.ActiveWarnings(right, decidedAt[^1]);
            warnings.Select(warning => warning.DecidedAt).Should().Equal(decidedAt);
            warnings.Should().OnlyContain(warning => warning.Ground == ReportGround.Insulting);
            FeedbackRight.SuspendedUntil(right, decidedAt[^1]).Should().Be(suspendedUntil);
        }
    }

    // Of next year, because the migration leaves out what has ended on the clock of the server.
    private static DateTimeOffset January(int day) => new(DateTimeOffset.UtcNow.Year + 1, 1, day, 10, 0, 0, TimeSpan.Zero);
}
