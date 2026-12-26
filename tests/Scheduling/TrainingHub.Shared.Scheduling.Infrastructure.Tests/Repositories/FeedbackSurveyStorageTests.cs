using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Settlements;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>
/// What is stored of a survey and of its answers, when it opens and whom it invites, judged on what a second session
/// reads (ADR 0220).
/// </summary>
public sealed class FeedbackSurveyStorageTests : IAsyncLifetime
{
    private static readonly DateTimeOffset CompletedAt = Moments.Now.AddDays(31);
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// AC-NOT-50. The transaction that completes a session opens its survey, counted from the instant of the completion.
    /// </summary>
    [Fact]
    public async Task TheCompletionOfASession_OpensItsSurveyInTheSameSave()
    {
        var session = PublishedSessions.Planned(TrainerCalendar.OpenFor(TrainerId.Generate()), days: 30);
        await using (var context = _store.OpenSession())
        {
            new TrainingSessionRepository(context).Add(session);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        var presumable = session.Occurrences.Single().Schedule.EndsAt + AttendanceSheet.PresumptionDelay;
        await using (var context = _store.OpenSession())
        {
            await new AttendanceSettlement(new TrainingSessionRepository(context), new EnrollmentRepository(context),
                new AttendanceSheetRepository(context), new FeedbackSurveyRepository(context), new MakeUpRepository(context),
                new SchedulingUnitOfWork(context), new ManualClock(presumable)).SettleDueAsync(10);
        }

        var survey = (await ReadAsync(session.Id.Value))!;
        survey.ClosesAt.Should().Be(presumable.AddDays(14));
    }

    /// <summary>
    /// ENR-109. An answer comes back as it was written, a comment left out included. Its author alone finds it, and a
    /// change replaces it whole.
    /// </summary>
    [Fact]
    public async Task AnAnswer_ComesBackAsItWasWritten_ToItsAuthorAlone()
    {
        var surveyed = await PublishedSessions.SurveyedAsync(_store, TrainerId.Generate(), 2, CompletedAt);
        var enrollment = surveyed.Present[0];
        var answer = await AnswerAsync(surveyed, enrollment, "Attentive, answers every question.");

        await using (var context = _store.OpenSession())
        {
            var repository = new FeedbackAnswerRepository(context);
            (await repository.GetOwnAsync(enrollment.Id, surveyed.Present[1].Participant)).Should().BeNull();
            var stored = (await repository.GetOwnAsync(enrollment.Id, enrollment.Participant))!;
            stored.Id.Should().Be(answer.Id);
            stored.TrainingSessionId.Should().Be(surveyed.Session.Id);
            stored.TrainerReview.Should().Be(Surveys.Review(5, "Attentive, answers every question."));
            stored.TrainingReview.Should().Be(Surveys.Review(3));

            var survey = (await new FeedbackSurveyRepository(context).GetBySessionAsync(surveyed.Session.Id))!;
            stored.Change(survey, Surveys.Review(4), Surveys.Review(2, "Too short."), null, CompletedAt).ShouldBeSuccess();
            repository.Update(stored);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var read = _store.OpenSession();
        var changed = (await new FeedbackAnswerRepository(read).GetBySessionsAsync([surveyed.Session.Id])).Single();
        changed.TrainerReview.Should().Be(Surveys.Review(4));
        changed.TrainingReview.Should().Be(Surveys.Review(2, "Too short."));
    }

    /// <summary>A deleted answer leaves no row, so its stars leave the averages and its comments are gone (ENR-112).</summary>
    [Fact]
    public async Task ADeletedAnswer_LeavesNoRow()
    {
        var surveyed = await PublishedSessions.SurveyedAsync(_store, TrainerId.Generate(), 2, CompletedAt);
        await AnswerAsync(surveyed, surveyed.Present[0]);
        await AnswerAsync(surveyed, surveyed.Present[1]);

        await using (var context = _store.OpenSession())
        {
            var repository = new FeedbackAnswerRepository(context);
            repository.Delete((await repository.GetByEnrollmentsAsync([surveyed.Present[0].Id])).Single());
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var read = _store.OpenSession();
        (await read.FeedbackAnswers.AsNoTracking().ToListAsync())
            .Should().ContainSingle().Which.EnrollmentId.Should().Be(surveyed.Present[1].Id);
    }

    /// <summary>Stars no participant can give fail the read rather than enter an average.</summary>
    [Theory]
    [InlineData(0, 3)]
    [InlineData(5, 6)]
    public async Task AStoredReviewTheDomainRefuses_FailsTheRead(int trainerStars, int trainingStars)
    {
        var surveyed = await PublishedSessions.SurveyedAsync(_store, TrainerId.Generate(), 1, CompletedAt);
        await AnswerAsync(surveyed, surveyed.Present[0]);
        await using var context = _store.OpenSession();
        await context.Database.ExecuteSqlAsync(
            $"UPDATE FeedbackAnswer SET TrainerStars = {trainerStars}, TrainingStars = {trainingStars}");

        var read = () => new FeedbackAnswerRepository(context).GetBySessionsAsync([surveyed.Session.Id]);

        await read.Should().ThrowAsync<InvalidOperationException>().WithMessage("The stars of a review*");
    }

    /// <summary>A second survey for one session is refused by the index.</summary>
    [Fact]
    public async Task ASecondSurveyForOneSession_IsRefused()
    {
        var surveyed = await PublishedSessions.SurveyedAsync(_store, TrainerId.Generate(), 1, CompletedAt);
        await using var context = _store.OpenSession();
        new FeedbackSurveyRepository(context).Add(FeedbackSurvey.Open(surveyed.Session, CompletedAt).ShouldBeSuccess());

        var save = () => context.SaveChangesAsync();

        await save.Should().ThrowAsync<DbUpdateException>();
    }

    /// <summary>
    /// AC-NOT-49. The invitation reaches those present at a class while the survey is open, by enrollment and by account,
    /// and nobody once it has closed.
    /// </summary>
    [Fact]
    public async Task Invitations_ReachThosePresent_UntilTheSurveyCloses()
    {
        var surveyed = await PublishedSessions.SurveyedAsync(_store, TrainerId.Generate(), 2, CompletedAt);
        var closesAt = CompletedAt.AddDays(14);
        await using var context = _store.OpenSession();
        var query = new FeedbackInvitationQuery(context);
        var everybody = surveyed.Present.Append(surveyed.Absent).Select(enrollment => enrollment.Id.Value).ToArray();

        (await query.GetByEnrollmentIdsAsync(everybody, closesAt.AddTicks(-1))).Keys
            .Should().BeEquivalentTo(surveyed.Present.Select(enrollment => enrollment.Id.Value));
        var byAccount = await query.GetByTrainingSessionIdAsync(surveyed.Session.Id.Value, CompletedAt);
        byAccount.Keys.Should().BeEquivalentTo(surveyed.Present.Select(enrollment => enrollment.Participant.Value));
        byAccount.Values.Should().OnlyContain(invitation => invitation.ClosesAt == closesAt && !invitation.Answered);

        (await query.GetByEnrollmentIdsAsync(everybody, closesAt)).Should().BeEmpty();
        (await query.GetByTrainingSessionIdAsync(Guid.NewGuid(), CompletedAt)).Should().BeEmpty();
        (await query.GetByEnrollmentIdsAsync([], CompletedAt)).Should().BeEmpty();
    }

    /// <summary>
    /// NOT-50. Whoever answered is told so while the survey is open and after it has closed, when the others are told
    /// nothing. A mark corrected to absent afterward changes nothing for them.
    /// </summary>
    [Fact]
    public async Task AnAnsweredSurvey_IsShownToItsAuthor_EvenOnceItHasClosed()
    {
        var surveyed = await PublishedSessions.SurveyedAsync(_store, TrainerId.Generate(), 2, CompletedAt);
        var author = surveyed.Present[0];
        await AnswerAsync(surveyed, author);
        await using (var context = _store.OpenSession())
        {
            var sheets = new AttendanceSheetRepository(context);
            var sheet = (await sheets.GetBySessionAsync(surveyed.Session.Id)).Single();
            sheet.CorrectMarkByAdministrator(author.Id, AttendanceMark.Present, AttendanceMark.Absent,
                AttendanceCorrectionReason.Create("Signed register").ShouldBeSuccess(), UserId.Generate(), CompletedAt).ShouldBeSuccess();
            sheets.Update(sheet);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var read = _store.OpenSession();
        var query = new FeedbackInvitationQuery(read);
        var everybody = surveyed.Present.Append(surveyed.Absent).Select(enrollment => enrollment.Id.Value).ToArray();

        (await query.GetByEnrollmentIdsAsync(everybody, CompletedAt)).ToDictionary(pair => pair.Key, pair => pair.Value.Answered)
            .Should().BeEquivalentTo(new Dictionary<Guid, bool>
            {
                [author.Id.Value] = true,
                [surveyed.Present[1].Id.Value] = false
            });
        (await query.GetByEnrollmentIdsAsync(everybody, CompletedAt.AddDays(15)))
            .Should().ContainSingle().Which.Value.Answered.Should().BeTrue();
    }

    private Task<FeedbackAnswer> AnswerAsync(SurveyedSession surveyed, Enrollment enrollment, string? comment = null)
        => PublishedSessions.AnswerAsync(_store, surveyed, enrollment, CompletedAt, comment);

    private async Task<FeedbackSurvey?> ReadAsync(Guid sessionId)
    {
        await using var context = _store.OpenSession();
        return await context.FeedbackSurveys.AsNoTracking().SingleOrDefaultAsync(survey =>
            survey.TrainingSessionId == Domain.Aggregates.TrainingSessionAggregate.TrainingSessionId.Create(sessionId));
    }
}
