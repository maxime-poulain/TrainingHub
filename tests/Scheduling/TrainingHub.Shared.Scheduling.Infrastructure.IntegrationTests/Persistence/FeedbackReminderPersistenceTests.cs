using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Reminders;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// The survey reminder ledger against a real SQL Server: the surveys due are found by the query a host runs, and the
/// host that comes second is refused by the key (ADR 0221).
/// </summary>
public sealed class FeedbackReminderPersistenceTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private static readonly DateTimeOffset CompletedAt = Moments.Now.AddDays(31);
    private static readonly DateTimeOffset ADayBefore = CompletedAt.AddDays(13);

    /// <summary>
    /// AC-NOT-58. Two hosts that read the same survey remind its participants once: the first commits its line and its
    /// facts, the second is refused whole.
    /// </summary>
    [Fact]
    public async Task TwoHostsOwedTheSameSurvey_TheSecondIsRefused_AndEachParticipantIsRemindedOnce()
    {
        await ASurveyAnsweredByNobodyAsync(participants: 2);
        await using var first = database.OpenScope();
        await using var second = database.OpenScope();
        var lateLedger = second.ServiceProvider.GetRequiredService<IFeedbackReminderLedger>();
        var readByTheSecond = await lateLedger.GetDueAsync(ADayBefore, ADayBefore + FeedbackReminders.LeadTime, 10);

        (await BatchOf(first).StageDueAsync(10)).Should().Be(1);

        var survey = readByTheSecond.Should().ContainSingle().Subject;
        lateLedger.Record(survey, ADayBefore);
        await second.ServiceProvider.GetRequiredService<IIntegrationEventPublisher<ISchedulingUnitOfWork>>()
            .PublishAsync(new FeedbackReminderDueIntegrationEvent(Guid.NewGuid(), survey.TrainingId));
        var commit = () => second.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

        await commit.Should().ThrowAsync<UniqueConstraintViolationException>("the key refuses a second line for the same survey");
        await using var after = database.OpenScope();
        var context = after.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        (await context.FeedbackReminders.CountAsync()).Should().Be(1);
        (await context.Set<OutboxMessage>().CountAsync(message => message.Name == "FeedbackReminderDue"))
            .Should().Be(2, "one fact per participant, and the refused save staged nothing");
        (await BatchOf(after).StageDueAsync(10)).Should().Be(0, "no survey is reminded of twice");
    }

    private static FeedbackReminders BatchOf(AsyncServiceScope scope)
        => new(
            scope.ServiceProvider.GetRequiredService<IFeedbackReminderLedger>(),
            scope.ServiceProvider.GetRequiredService<IFeedbackInvitationQuery>(),
            scope.ServiceProvider.GetRequiredService<IIntegrationEventPublisher<ISchedulingUnitOfWork>>(),
            scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>(),
            new ADayBeforeClock());

    private async Task ASurveyAnsweredByNobodyAsync(int participants)
    {
        var session = Sessions.Published().Session;
        var enrollments = Enumerable.Range(0, participants).Select(_ => Surveys.Enroll(session)).ToArray();
        var sheet = Surveys.GivenClass(session, 0, AttendanceMark.Present, enrollments);
        Surveys.Complete(session);

        await using var scope = database.OpenScope();
        scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().Add(session);
        scope.ServiceProvider.GetRequiredService<IAttendanceSheetRepository>().Add(sheet);
        scope.ServiceProvider.GetRequiredService<IFeedbackSurveyRepository>()
            .Add(FeedbackSurvey.Open(session, CompletedAt).ShouldBeSuccess());
        foreach (var enrollment in enrollments)
        {
            scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>().Add(enrollment);
        }

        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
    }

    private sealed class ADayBeforeClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ADayBefore;
    }
}
