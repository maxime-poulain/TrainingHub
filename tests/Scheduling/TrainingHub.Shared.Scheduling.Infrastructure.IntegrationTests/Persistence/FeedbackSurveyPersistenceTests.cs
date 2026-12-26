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
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// What only a SQL Server can say about a survey and its answers: who wins when two requests arrive at once, and that a
/// session has one survey (ADR 0220). It also settles two reports, two decisions and two warnings at once (ADR 0222, ADR 0225).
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
        readByLater.Change(survey, Surveys.Review(1), Surveys.Review(1), null, CompletedAt).ShouldBeSuccess();
        Answers(later).Update(readByLater);
        if (deleted)
        {
            Answers(earlier).Delete(readByEarlier);
        }
        else
        {
            readByEarlier.Change(survey, Surveys.Review(4), Surveys.Review(4), null, CompletedAt).ShouldBeSuccess();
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

    /// <summary>
    /// AC-ENR-99. Two administrators who read the same report decide at once: the version of the answer refuses the second,
    /// whichever came first, and the author is warned once at most.
    /// </summary>
    /// <param name="removedFirst">Whether the removal is saved before the decision to keep.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoDecisionsAtOnce_CountOnce(bool removedFirst)
    {
        var (session, report) = await ReportedAsync();
        await using var removing = database.OpenScope();
        await using var keeping = database.OpenScope();
        await RemoveAsync(removing, report);
        var kept = (await Answers(keeping).GetByReportAsync(report))!;
        kept.KeepComment(report, UserId.Generate(), CompletedAt).ShouldBeSuccess();
        Answers(keeping).Update(kept);

        await SaveAsync(removedFirst ? removing : keeping);
        var second = () => SaveAsync(removedFirst ? keeping : removing);

        await second.Should().ThrowAsync<ConcurrencyConflictException>();
        (await ReadAsync(session)).SelectMany(answer => answer.Reports).Select(decided => decided.Status)
            .Should().Equal(removedFirst ? [] : [ReportStatus.Kept]);
        (await WarningsAsync(kept.Author)).Should().HaveCount(removedFirst ? 1 : 0);
    }

    /// <summary>
    /// AC-ENR-103, ENR-120. The author deletes the answer while an administrator removes it. When the author is first, no
    /// comment comes back and nobody is warned. When the administrator is first, the author deletes nothing.
    /// </summary>
    /// <param name="removedFirst">Whether the removal is saved before the author's deletion.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARemovalAgainstADeletion_LetsTheFirstWin(bool removedFirst)
    {
        var (session, report) = await ReportedAsync();
        await using var author = database.OpenScope();
        await using var administrator = database.OpenScope();
        var read = (await Answers(author).GetByReportAsync(report))!;
        Answers(author).Delete(read);
        await RemoveAsync(administrator, report);

        await SaveAsync(removedFirst ? administrator : author);
        var second = () => SaveAsync(removedFirst ? author : administrator);

        await second.Should().ThrowAsync<ConcurrencyConflictException>();
        (await ReadAsync(session)).Should().BeEmpty();
        (await WarningsAsync(read.Author)).Should().HaveCount(removedFirst ? 1 : 0);
    }

    /// <summary>ENR-116. Two visitors report a comment at the same instant: it waits for one decision, not two.</summary>
    [Fact]
    public async Task TwoReportsAtOnce_CountOnce()
    {
        var (session, answer) = await AnsweredAsync();
        await using var earlier = database.OpenScope();
        await using var later = database.OpenScope();
        foreach (var scope in new[] { earlier, later })
        {
            var read = (await Answers(scope).GetByCommentAsync(answer.TrainerCommentId))!;
            read.ReportComment(answer.TrainerCommentId, ReportGround.Insulting, CompletedAt).ShouldBeSuccess();
            Answers(scope).Update(read);
        }

        await SaveAsync(earlier);
        var second = () => SaveAsync(later);

        await second.Should().ThrowAsync<Exception>().Where(lost => lost is ConcurrencyConflictException || lost is UniqueConstraintViolationException);
        (await ReadAsync(session)).Single().Reports.Should().ContainSingle();
    }

    /// <summary>
    /// AC-ENR-126. Two answers of one member are removed at once, and both removals read the same warnings. The server
    /// refuses the second, so two administrators never give the third warning twice. Sent again, it counts what the first
    /// one changed: a second warning, or none at all once the suspension has started.
    /// </summary>
    /// <param name="before">How many warnings already count.</param>
    /// <param name="after">How many count once both answers are removed.</param>
    /// <param name="suspends">Whether the right to answer is then suspended.</param>
    [Theory]
    [InlineData(0, 2, false)]
    [InlineData(2, 3, true)]
    public async Task TwoRemovalsForOneMemberAtOnce_NeverReadTheSameWarnings(int before, int after, bool suspends)
    {
        var member = UserId.Generate();
        var (sessionOfFirst, first) = await ReportedAsync(member);
        var (sessionOfSecond, second) = await ReportedAsync(member);
        if (before > 0)
        {
            await using var warning = database.OpenScope();
            Rights(warning).Add(Surveys.Warned(member, [.. Enumerable.Range(1, before).Select(day => CompletedAt.AddDays(-day))]));
            await SaveAsync(warning);
        }

        await using var earlier = database.OpenScope();
        await using var later = database.OpenScope();
        await RemoveAsync(earlier, first);
        await RemoveAsync(later, second);

        await SaveAsync(earlier);
        var lost = () => SaveAsync(later);
        await lost.Should().ThrowAsync<Exception>().Where(conflict => conflict is ConcurrencyConflictException || conflict is UniqueConstraintViolationException);
        (await ReadAsync(sessionOfFirst)).Should().BeEmpty();
        (await ReadAsync(sessionOfSecond)).Should().ContainSingle("nothing of the refused removal was kept");

        await using var again = database.OpenScope();
        await RemoveAsync(again, second, CompletedAt.AddMinutes(1));
        await SaveAsync(again);
        (await ReadAsync(sessionOfSecond)).Should().BeEmpty();
        (await WarningsAsync(member)).Should().HaveCount(after);
        await using var read = database.OpenScope();
        FeedbackRight.SuspendedUntil(await Rights(read).GetByMemberAsync(member), CompletedAt.AddMinutes(1))
            .Should().Be(suspends ? CompletedAt.AddDays(90) : null, "the first of the two started it, and the second moves nothing");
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

    private static (TrainingSession Session, AttendanceSheet[] Sheets, Enrollment[] Enrollments) ACompletedSession(
        int participants, UserId? member = null)
    {
        var (session, _) = Sessions.Published();
        var enrollments = Enumerable.Range(0, participants).Select(_ => Surveys.Enroll(session, member)).ToArray();
        var sheet = Surveys.GivenClass(session, 0, AttendanceMark.Present, enrollments);
        Surveys.Complete(session);

        return (session, [sheet], enrollments);
    }

    private async Task<(TrainingSession Session, FeedbackAnswer Answer)> AnsweredAsync(UserId? member = null)
    {
        var (session, sheets, enrollments) = ACompletedSession(1, member);
        var answer = Surveys.Answered(await OpenAsync(session), enrollments[0], sheets, CompletedAt, 1, 1, "Idiot.");
        await using var scope = database.OpenScope();
        Answers(scope).Add(answer);
        await SaveAsync(scope);
        return (session, answer);
    }

    private async Task<(TrainingSession Session, CommentReportId Report)> ReportedAsync(UserId? member = null)
    {
        var (session, answer) = await AnsweredAsync(member);
        await using var scope = database.OpenScope();
        var stored = (await Answers(scope).GetByCommentAsync(answer.TrainerCommentId))!;
        stored.ReportComment(answer.TrainerCommentId, ReportGround.Insulting, CompletedAt).ShouldBeSuccess();
        Answers(scope).Update(stored);
        await SaveAsync(scope);
        return (session, stored.Reports.Single().Id);
    }

    // What the use case stages: the answer goes, what the administration keeps takes its place, and the author is warned.
    private static async Task RemoveAsync(AsyncServiceScope scope, CommentReportId report, DateTimeOffset? now = null)
    {
        var answer = (await Answers(scope).GetByReportAsync(report))!;
        var removed = RemovedAnswer.Replace(answer, report, UserId.Generate(), now ?? CompletedAt).ShouldBeSuccess();
        Answers(scope).Delete(answer);
        scope.ServiceProvider.GetRequiredService<IRemovedAnswerRepository>().Add(removed);
        if (await Rights(scope).GetByAuthorOfAsync(removed) is { } right)
        {
            right.Warn(removed).ShouldBeSuccess();
            Rights(scope).Update(right);
        }
        else
        {
            Rights(scope).Add(FeedbackRight.OpenWith(removed).ShouldBeSuccess());
        }
    }

    private async Task<IReadOnlyList<Warning>> WarningsAsync(UserId member)
    {
        await using var scope = database.OpenScope();
        return FeedbackRight.ActiveWarnings(await Rights(scope).GetByMemberAsync(member), CompletedAt);
    }

    private static IFeedbackRightRepository Rights(AsyncServiceScope scope)
        => scope.ServiceProvider.GetRequiredService<IFeedbackRightRepository>();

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
