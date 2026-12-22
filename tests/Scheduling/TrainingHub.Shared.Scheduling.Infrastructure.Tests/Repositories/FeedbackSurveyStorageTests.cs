using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Settlements;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>
/// What is stored of a survey, when it opens and whom it invites, judged on what a second session reads (ADR 0204).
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
        survey.Tally.Should().Be(FeedbackTally.Empty);
        survey.Receipts.Enrollments.Should().BeEmpty();
    }

    /// <summary>
    /// AC-ENR-77. After two answers the row holds totals and two sorted identifiers. No other table changed, so no
    /// row, key or instant belongs to one answer.
    /// </summary>
    [Fact]
    public async Task Answers_ChangeOneRowOfTotals_AndNothingElse()
    {
        var surveyed = await PublishedSessions.SurveyedAsync(_store, TrainerId.Generate(), 2, CompletedAt);
        await using (var context = _store.OpenSession())
        {
            var repository = new FeedbackSurveyRepository(context);
            var survey = (await repository.GetBySessionAsync(surveyed.Session.Id))!;
            var sheets = await new AttendanceSheetRepository(context).GetBySessionAsync(surveyed.Session.Id);
            foreach (var enrollment in surveyed.Present.OrderByDescending(enrollment => enrollment.Id.Value))
            {
                survey.Answer(enrollment, sheets, Surveys.Answer(5, 4, 3, 2), CompletedAt.AddDays(1)).ShouldBeSuccess();
            }

            repository.Update(survey);
            context.ChangeTracker.DetectChanges();
            context.ChangeTracker.Entries().Where(entry => entry.State != EntityState.Unchanged)
                .Select(entry => entry.Entity).Should().Equal(survey);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var read = _store.OpenSession();
        var document = await read.Database
            .SqlQuery<string>($"SELECT Receipts AS Value FROM FeedbackSurvey").SingleAsync();
        var sorted = surveyed.Present.Select(enrollment => enrollment.Id.Value).Order().ToArray();
        System.Text.Json.JsonSerializer.Deserialize<Guid[]>(document).Should().Equal(sorted);
        var stored = (await ReadAsync(surveyed.Session.Id.Value))!;
        stored.Tally.Should().BeEquivalentTo(new
        {
            AnswerCount = 2,
            ContentPoints = 10,
            TrainerPoints = 8,
            OrganizationPoints = 6,
            RecommendationPoints = 4
        });
        stored.Receipts.Enrollments.Select(id => id.Value).Should().Equal(sorted);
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

    /// <summary>A row that repeats a receipt fails the read and names its column.</summary>
    [Fact]
    public async Task AReceiptStoredTwice_FailsTheRead()
    {
        const string twice = "[\"0197f6a0-0000-7000-8000-000000000001\",\"0197f6a0-0000-7000-8000-000000000001\"]";
        var surveyed = await PublishedSessions.SurveyedAsync(_store, TrainerId.Generate(), 1, CompletedAt);
        await using (var context = _store.OpenSession())
        {
            await context.Database.ExecuteSqlAsync($"UPDATE FeedbackSurvey SET Receipts = {twice}");
        }

        var read = () => ReadAsync(surveyed.Session.Id.Value);

        await read.Should().ThrowAsync<InvalidOperationException>().WithMessage("*Receipts*");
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

    private async Task<FeedbackSurvey?> ReadAsync(Guid sessionId)
    {
        await using var context = _store.OpenSession();
        return await context.FeedbackSurveys.AsNoTracking().SingleOrDefaultAsync(survey =>
            survey.TrainingSessionId == Domain.Aggregates.TrainingSessionAggregate.TrainingSessionId.Create(sessionId));
    }
}
