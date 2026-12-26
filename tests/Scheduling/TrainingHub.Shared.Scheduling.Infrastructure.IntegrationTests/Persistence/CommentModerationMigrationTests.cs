using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>A private database for the comments written before one could be reported, and the way back (ADR 0222).</summary>
public sealed class CommentModerationMigrationTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private const string BeforeModeration = "20261226054645_RemindOfClosingSurveys";

    /// <summary>
    /// Every comment already stored keeps its text and gets an identifier of its own, so each can be reported. Going back
    /// drops the reports and leaves the answers.
    /// </summary>
    [Fact]
    public async Task ExistingComments_CanBeReported_EachOnItsOwn()
    {
        var completedAt = Moments.Now.AddDays(31);
        var (session, _) = Sessions.Published();
        var enrollments = Enumerable.Range(0, 3).Select(_ => Surveys.Enroll(session)).ToArray();
        var sheet = Surveys.GivenClass(session, 0, AttendanceMark.Present, enrollments);
        Surveys.Complete(session);
        var survey = FeedbackSurvey.Open(session, completedAt).ShouldBeSuccess();
        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        context.Add(survey);
        context.AddRange(enrollments.Select(enrollment =>
        {
            var answer = Surveys.Answered(survey, enrollment, [sheet], completedAt, comment: "Idiot.");
            answer.ReportComment(answer.TrainerCommentId, ReportGround.Insulting, completedAt).ShouldBeSuccess();
            return answer;
        }));
        await context.SaveChangesAsync();
        var migrator = context.GetService<IMigrator>();

        await migrator.MigrateAsync(BeforeModeration);
        await migrator.MigrateAsync();

        await using var fresh = database.OpenScope();
        var answers = await fresh.ServiceProvider.GetRequiredService<SchedulingDbContext>().FeedbackAnswers.ToListAsync();
        answers.Should().HaveCount(3).And.OnlyContain(answer => answer.TrainerReview.Comment == "Idiot." && answer.Reports.Count == 0);
        answers.SelectMany(answer => new FeedbackCommentId[] { answer.TrainerCommentId, answer.TrainingCommentId })
            .Should().OnlyHaveUniqueItems().And.NotContain(id => id.Value == Guid.Empty);
        var one = answers[0];
        one.ReportComment(one.TrainerCommentId, ReportGround.Insulting, completedAt).ShouldBeSuccess();
        fresh.ServiceProvider.GetRequiredService<IFeedbackAnswerRepository>().Update(one);
        await fresh.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
    }
}
