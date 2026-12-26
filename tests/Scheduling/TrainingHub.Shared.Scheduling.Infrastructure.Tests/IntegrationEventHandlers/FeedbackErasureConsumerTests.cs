using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.IntegrationEventHandlers;

/// <summary>
/// The consumer through which the answers of an erased account to feedback surveys go with it (ADR 0220), and the ones
/// the administration removed, with what they cost the member (ADR 0225).
/// </summary>
public sealed class FeedbackErasureConsumerTests : IAsyncLifetime
{
    private static readonly DateTimeOffset CompletedAt = Moments.Now.AddDays(31);
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// AC-ENR-95. Every answer of the account is deleted, from every session, and the answers of the others stay. The
    /// fact delivered again changes nothing.
    /// </summary>
    [Fact]
    public async Task AnErasedAccount_TakesAllItsAnswersWithIt()
    {
        var erased = UserId.Generate();
        var first = await PublishedSessions.SurveyedAsync(_store, TrainerId.Generate(), 2, CompletedAt, erased);
        var second = await PublishedSessions.SurveyedAsync(_store, TrainerId.Generate(), 1, CompletedAt, erased);
        await PublishedSessions.AnswerAsync(_store, first, first.Present[0], CompletedAt, "Attentive.");
        await PublishedSessions.AnswerAsync(_store, second, second.Present[0], CompletedAt);
        var kept = await PublishedSessions.AnswerAsync(_store, first, first.Present[1], CompletedAt);

        await DeliverAsync(erased);
        await DeliverAsync(erased);

        await using var read = _store.OpenSession();
        (await read.FeedbackAnswers.AsNoTracking().ToListAsync()).Should().ContainSingle().Which.Id.Should().Be(kept.Id);
    }

    /// <summary>
    /// AC-ENR-125. An answer the administration removed names the account, so it goes too, with the warnings and the
    /// suspension. What concerns somebody else stays. The fact delivered again changes nothing.
    /// </summary>
    [Fact]
    public async Task AnErasedAccount_TakesItsRemovedAnswersAndWarningsWithIt()
    {
        var erased = UserId.Generate();
        var surveyed = await PublishedSessions.SurveyedAsync(_store, TrainerId.Generate(), 2, CompletedAt, erased);
        foreach (var enrollment in surveyed.Present)
        {
            await PublishedSessions.AnswerAsync(_store, surveyed, enrollment, CompletedAt, "Idiot.");
            await PublishedSessions.RemoveAnswerAsync(_store, enrollment, CompletedAt);
        }

        await using (var context = _store.OpenSession())
        {
            var rights = new FeedbackRightRepository(context);
            var right = (await rights.GetByMemberAsync(erased))!;
            right.Warn(Surveys.Removed(erased, CompletedAt)).ShouldBeSuccess();
            right.Warn(Surveys.Removed(erased, CompletedAt)).ShouldBeSuccess();
            FeedbackRight.SuspendedUntil(right, CompletedAt).Should().NotBeNull();
            rights.Update(right);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await DeliverAsync(erased);
        await DeliverAsync(erased);

        await using var read = _store.OpenSession();
        (await read.RemovedAnswers.AsNoTracking().ToListAsync())
            .Should().ContainSingle().Which.Author.Should().Be(surveyed.Present[1].Participant);
        (await read.FeedbackRights.AsNoTracking().ToListAsync())
            .Should().ContainSingle().Which.Id.Should().Be(surveyed.Present[1].Participant);
    }

    private async Task DeliverAsync(UserId account)
    {
        await using var context = _store.OpenSession();
        await new DeleteFeedbackAnswersWhenAccountErasedIntegrationEventHandler(
                new FeedbackAnswerRepository(context), new RemovedAnswerRepository(context), new FeedbackRightRepository(context),
                new SchedulingUnitOfWork(context))
            .HandleAsync(new AccountErasedIntegrationEvent(account.Value, "erased@example.com", "erased@example.com", null), CancellationToken.None);
    }
}
