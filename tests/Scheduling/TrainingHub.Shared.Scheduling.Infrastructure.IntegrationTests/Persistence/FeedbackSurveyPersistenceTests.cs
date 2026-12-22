using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// What only a SQL Server can say about a survey: that two answers sent at once do not both win, and that a
/// session has one survey (ADR 0204).
/// </summary>
public sealed class FeedbackSurveyPersistenceTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private static readonly DateTimeOffset CompletedAt = Moments.Now.AddDays(31);

    /// <summary>
    /// AC-ENR-76. Two tabs read the survey before either saves. The second save is refused, and on reading again
    /// the enrollment has already answered.
    /// </summary>
    [Fact]
    public async Task TwoAnswersOfOneEnrollmentAtOnce_CountOnce()
    {
        var (session, sheets, enrollments) = ACompletedSession(1);
        await AddAsync(FeedbackSurvey.Open(session, CompletedAt).ShouldBeSuccess());

        await ShouldKeepTheFirstAnswerAloneAsync(session.Id, sheets, enrollments[0], enrollments[0]);

        var stored = (await ReadAsync(session.Id))!;
        stored.Answer(enrollments[0], sheets, Surveys.Answer(1), CompletedAt)
            .ShouldContainError(FeedbackSurveyErrorCodes.AlreadyAnswered);
    }

    /// <summary>Two participants who answer at the same instant collide too. The second one can send theirs again.</summary>
    [Fact]
    public async Task TwoParticipantsAnsweringAtOnce_TheSecondAnswersAgain()
    {
        var (session, sheets, enrollments) = ACompletedSession(2);
        await AddAsync(FeedbackSurvey.Open(session, CompletedAt).ShouldBeSuccess());

        await ShouldKeepTheFirstAnswerAloneAsync(session.Id, sheets, enrollments[0], enrollments[1]);

        await using (var again = database.OpenScope())
        {
            var survey = (await Surveying(again).GetBySessionAsync(session.Id))!;
            survey.Answer(enrollments[1], sheets, Surveys.Answer(1), CompletedAt).ShouldBeSuccess();
            await CommitAsync(again, survey);
        }

        var stored = (await ReadAsync(session.Id))!;
        stored.Tally.AnswerCount.Should().Be(2);
        stored.Tally.ContentPoints.Should().Be(6);
    }

    /// <summary>A second survey for one session is refused by the index.</summary>
    [Fact]
    public async Task ASecondSurveyForOneSession_IsRefusedAsAUniquenessViolation()
    {
        var (session, _, _) = ACompletedSession(1);
        await AddAsync(FeedbackSurvey.Open(session, CompletedAt).ShouldBeSuccess());

        var second = () => AddAsync(FeedbackSurvey.Open(session, CompletedAt).ShouldBeSuccess());

        await second.Should().ThrowAsync<UniqueConstraintViolationException>();
    }

    private async Task ShouldKeepTheFirstAnswerAloneAsync(
        TrainingSessionId sessionId, AttendanceSheet[] sheets, Enrollment first, Enrollment second)
    {
        await using var earlier = database.OpenScope();
        await using var later = database.OpenScope();
        var readByEarlier = (await Surveying(earlier).GetBySessionAsync(sessionId))!;
        var readByLater = (await Surveying(later).GetBySessionAsync(sessionId))!;
        readByEarlier.Answer(first, sheets, Surveys.Answer(5), CompletedAt).ShouldBeSuccess();
        readByLater.Answer(second, sheets, Surveys.Answer(1), CompletedAt).ShouldBeSuccess();

        await CommitAsync(earlier, readByEarlier);
        var commit = () => CommitAsync(later, readByLater);

        await commit.Should().ThrowAsync<ConcurrencyConflictException>();
        var stored = (await ReadAsync(sessionId))!;
        stored.Tally.AnswerCount.Should().Be(1);
        stored.Tally.ContentPoints.Should().Be(5);
        stored.Receipts.Enrollments.Should().Equal(first.Id);
    }

    private static (TrainingSession Session, AttendanceSheet[] Sheets, Enrollment[] Enrollments) ACompletedSession(int participants)
    {
        var (session, _) = Sessions.Published();
        var enrollments = Enumerable.Range(0, participants).Select(_ => Surveys.Enroll(session)).ToArray();
        var sheet = Surveys.GivenClass(session, 0, AttendanceMark.Present, enrollments);
        Surveys.Complete(session);

        return (session, [sheet], enrollments);
    }

    private static IFeedbackSurveyRepository Surveying(AsyncServiceScope scope)
        => scope.ServiceProvider.GetRequiredService<IFeedbackSurveyRepository>();

    private async Task AddAsync(FeedbackSurvey survey)
    {
        await using var scope = database.OpenScope();
        Surveying(scope).Add(survey);
        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
    }

    private static async Task CommitAsync(AsyncServiceScope scope, FeedbackSurvey survey)
    {
        Surveying(scope).Update(survey);
        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
    }

    private async Task<FeedbackSurvey?> ReadAsync(TrainingSessionId sessionId)
    {
        await using var scope = database.OpenScope();
        return await Surveying(scope).GetBySessionAsync(sessionId);
    }
}
