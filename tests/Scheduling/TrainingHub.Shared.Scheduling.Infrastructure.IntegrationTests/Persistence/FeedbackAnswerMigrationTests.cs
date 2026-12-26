using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>A private database for the surveys that added up anonymous answers, and the way back (ADR 0220).</summary>
public sealed class FeedbackAnswerMigrationTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private const string BeforeAnswers = "20261223230646_KeepWaitingPriority";

    /// <summary>
    /// A survey opened before keeps its deadline and loses its totals, so whoever answered is invited again. Going back
    /// leaves it as though nobody had answered.
    /// </summary>
    [Fact]
    public async Task AnOpenSurvey_KeepsItsDeadline_AndLosesItsTotals()
    {
        var completedAt = Moments.Now.AddDays(31);
        var (session, _) = Sessions.Published();
        Surveys.Complete(session);
        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        context.Add(FeedbackSurvey.Open(session, completedAt).ShouldBeSuccess());
        await context.SaveChangesAsync();
        var migrator = context.GetService<IMigrator>();

        await migrator.MigrateAsync(BeforeAnswers);
        (await context.Database.SqlQuery<string>($"SELECT [Receipts] AS [Value] FROM [scheduling].[FeedbackSurvey]").SingleAsync())
            .Should().Be("[]");
        await context.Database.ExecuteSqlAsync(
            $"UPDATE [scheduling].[FeedbackSurvey] SET [AnswerCount] = 1, [TrainerPoints] = 5, [ContentPoints] = 5, [OrganizationPoints] = 5, [RecommendationPoints] = 5");
        await migrator.MigrateAsync();

        await using var fresh = database.OpenScope();
        var read = fresh.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        (await read.FeedbackSurveys.AsNoTracking().SingleAsync()).ClosesAt.Should().Be(completedAt.AddDays(14));
        (await read.FeedbackAnswers.AsNoTracking().AnyAsync()).Should().BeFalse();
    }
}
