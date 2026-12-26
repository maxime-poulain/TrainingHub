using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.IntegrationEventHandlers;

/// <summary>
/// The consumer through which the answers of an erased account to feedback surveys go with it (ADR 0220).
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

    private async Task DeliverAsync(UserId account)
    {
        await using var context = _store.OpenSession();
        await new DeleteFeedbackAnswersWhenAccountErasedIntegrationEventHandler(
                new FeedbackAnswerRepository(context), new SchedulingUnitOfWork(context))
            .HandleAsync(new AccountErasedIntegrationEvent(account.Value, "erased@example.com", "erased@example.com", null), CancellationToken.None);
    }
}
