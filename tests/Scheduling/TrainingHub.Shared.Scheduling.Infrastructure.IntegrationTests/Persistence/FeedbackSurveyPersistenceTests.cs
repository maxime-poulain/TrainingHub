using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// What only a SQL Server can say about a survey and its answers: who wins when two requests arrive at once, and that a
/// session has one survey (ADR 0220).
/// </summary>
public sealed class FeedbackSurveyPersistenceTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private static readonly DateTimeOffset CompletedAt = Moments.Now.AddDays(31);

    /// <summary>
    /// AC-ENR-76. Two tabs send a first answer and neither finds one. The index refuses the second save, and the first
    /// answer stands whole.
    /// </summary>
    [Fact]
    public async Task TwoAnswersOfOneEnrollmentAtOnce_CountOnce()
    {
        var (session, sheets, enrollments) = ACompletedSession(1);
        var survey = await OpenAsync(session);
        await using var earlier = database.OpenScope();
        await using var later = database.OpenScope();
        Answers(earlier).Add(Surveys.Answered(survey, enrollments[0], sheets, CompletedAt, 5, 5, "First."));
        Answers(later).Add(Surveys.Answered(survey, enrollments[0], sheets, CompletedAt, 1, 1, "Second."));

        await SaveAsync(earlier);
        var second = () => SaveAsync(later);

        await second.Should().ThrowAsync<UniqueConstraintViolationException>();
        (await ReadAsync(session)).Should().ContainSingle().Which.TrainerReview.Should().Be(Surveys.Review(5, "First."));
    }

    /// <summary>ENR-96. Two participants who answer at the same instant are both recorded: they share no row.</summary>
    [Fact]
    public async Task TwoParticipantsAnsweringAtOnce_AreBothRecorded()
    {
        var (session, sheets, enrollments) = ACompletedSession(2);
        var survey = await OpenAsync(session);
        await using var earlier = database.OpenScope();
        await using var later = database.OpenScope();
        Answers(earlier).Add(Surveys.Answered(survey, enrollments[0], sheets, CompletedAt));
        Answers(later).Add(Surveys.Answered(survey, enrollments[1], sheets, CompletedAt));

        await SaveAsync(earlier);
        await SaveAsync(later);

        (await ReadAsync(session)).Select(answer => answer.EnrollmentId)
            .Should().BeEquivalentTo(enrollments.Select(enrollment => enrollment.Id));
    }

    /// <summary>ENR-110. A change that read the answer before it was changed or deleted is refused, and mixes nothing.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AChange_AgainstAnotherChangeOrADeletion_IsRefused(bool deleted)
    {
        var (session, sheets, enrollments) = ACompletedSession(1);
        var survey = await OpenAsync(session);
        await using (var first = database.OpenScope())
        {
            Answers(first).Add(Surveys.Answered(survey, enrollments[0], sheets, CompletedAt));
            await SaveAsync(first);
        }

        await using var earlier = database.OpenScope();
        await using var later = database.OpenScope();
        var readByEarlier = (await Answers(earlier).GetOwnAsync(enrollments[0].Id, enrollments[0].Participant))!;
        var readByLater = (await Answers(later).GetOwnAsync(enrollments[0].Id, enrollments[0].Participant))!;
        readByLater.Change(survey, Surveys.Review(1), Surveys.Review(1), CompletedAt).ShouldBeSuccess();
        Answers(later).Update(readByLater);
        if (deleted)
        {
            Answers(earlier).Delete(readByEarlier);
        }
        else
        {
            readByEarlier.Change(survey, Surveys.Review(4), Surveys.Review(4), CompletedAt).ShouldBeSuccess();
            Answers(earlier).Update(readByEarlier);
        }

        await SaveAsync(earlier);
        var second = () => SaveAsync(later);

        await second.Should().ThrowAsync<ConcurrencyConflictException>();
        (await ReadAsync(session)).Select(answer => answer.TrainerReview.Stars).Should().Equal(deleted ? [] : [4]);
    }

    /// <summary>
    /// AC-ENR-116 and AC-ENR-119. SQL Server adds the stars up and pages the comments of a training and of a trainer, the
    /// latest first, and counts nothing of an answer without a comment but its stars (ADR 0223).
    /// </summary>
    [Fact]
    public async Task ThePublicReviews_AreAddedUpAndPagedByTheServer()
    {
        var (session, sheets, enrollments) = ACompletedSession(4);
        var survey = await OpenAsync(session);
        await using (var scope = database.OpenScope())
        {
            scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().Add(session);
            await SaveAsync(scope);
        }

        foreach (var (enrollment, comment) in enrollments.Zip(["First.", null, "Third.", "Fourth."]))
        {
            await using var scope = database.OpenScope();
            Answers(scope).Add(Surveys.Answered(survey, enrollment, sheets, CompletedAt, 5, comment is null ? 1 : 4, comment, comment));
            await SaveAsync(scope);
        }

        await using var read = database.OpenScope();
        var answers = Answers(read);
        var second = new PageRequest { Page = 2, PageSize = 2 };

        (await answers.GetTrainingRatingAsync(session.TrainingId)).Should().Be(PublicRating.Create(4, 13).ShouldBeSuccess());
        (await answers.GetTrainerRatingAsync(session.TrainerId)).Should().Be(PublicRating.Create(4, 20).ShouldBeSuccess());
        (await answers.GetTrainingRatingAsync(TrainingId.Generate())).Should().BeNull();
        (await answers.GetTrainingCommentsPageAsync(session.TrainingId, new PageRequest())).Items
            .Select(answer => answer.TrainingReview.Comment).Should().Equal("Fourth.", "Third.", "First.");
        var onTheTrainer = await answers.GetTrainerCommentsPageAsync(session.TrainerId, second);
        onTheTrainer.TotalCount.Should().Be(3);
        onTheTrainer.Items.Select(answer => answer.TrainerReview.Comment).Should().Equal("First.");
    }

    /// <summary>A second survey for one session is refused by the index.</summary>
    [Fact]
    public async Task ASecondSurveyForOneSession_IsRefusedAsAUniquenessViolation()
    {
        var (session, _, _) = ACompletedSession(1);
        await OpenAsync(session);

        var second = () => OpenAsync(session);

        await second.Should().ThrowAsync<UniqueConstraintViolationException>();
    }

    private static (TrainingSession Session, AttendanceSheet[] Sheets, Enrollment[] Enrollments) ACompletedSession(int participants)
    {
        var (session, _) = Sessions.Published();
        var enrollments = Enumerable.Range(0, participants).Select(_ => Surveys.Enroll(session)).ToArray();
        var sheet = Surveys.GivenClass(session, 0, AttendanceMark.Present, enrollments);
        Surveys.Complete(session);

        return (session, [sheet], enrollments);
    }

    private static IFeedbackAnswerRepository Answers(AsyncServiceScope scope)
        => scope.ServiceProvider.GetRequiredService<IFeedbackAnswerRepository>();

    private static Task SaveAsync(AsyncServiceScope scope)
        => scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

    private async Task<FeedbackSurvey> OpenAsync(TrainingSession session)
    {
        var survey = FeedbackSurvey.Open(session, CompletedAt).ShouldBeSuccess();
        await using var scope = database.OpenScope();
        scope.ServiceProvider.GetRequiredService<IFeedbackSurveyRepository>().Add(survey);
        await SaveAsync(scope);
        return survey;
    }

    private async Task<IReadOnlyList<FeedbackAnswer>> ReadAsync(TrainingSession session)
    {
        await using var scope = database.OpenScope();
        return await Answers(scope).GetBySessionsAsync([session.Id]);
    }
}
