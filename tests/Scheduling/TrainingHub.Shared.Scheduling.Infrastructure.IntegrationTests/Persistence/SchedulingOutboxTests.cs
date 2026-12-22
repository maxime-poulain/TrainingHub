using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Infrastructure.Outbox;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// Scheduling's own outbox against a real SQL Server: a fact staged by Scheduling's save, in
/// Scheduling's schema, and claimed from there by the one statement written in SQL (ADR 0132).
/// </summary>
/// <remarks>
/// What SQLite cannot say: the claim is an <c>UPDATE … OUTPUT</c> under <c>READPAST</c>, and the
/// table it names is now read from the context's model, schema included. A claim that still named
/// the default schema would find no table here, or the Catalog's.
/// </remarks>
public sealed class SchedulingOutboxTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    /// <summary>
    /// A fact staged through Scheduling's unit of work, is written to its schema and claimed from it.
    /// </summary>
    [Fact]
    public async Task AFactStagedThroughSchedulingsUnitOfWork_IsWrittenToItsSchema_AndClaimedFromIt()
    {
        var fact = new TrainingSessionCanceledIntegrationEvent(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "BelowMinimum", true, DateTimeOffset.UtcNow);

        await using (var scope = database.OpenScope())
        {
            await scope.ServiceProvider.GetRequiredService<IIntegrationEventPublisher<ISchedulingUnitOfWork>>()
                .PublishAsync(fact);
            await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        }

        await using (var scope = database.OpenScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
            var claimed = await new OutboxProcessor(
                    new OutboxSession(context),
                    new IntegrationEventDispatcher([], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], [], []),
                    TimeProvider.System,
                    Options.Create(new OutboxOptions()),
                    NullLogger<OutboxProcessor>.Instance)
                .ProcessBatchAsync("scheduling-outbox-test", CancellationToken.None);

            claimed.Should().BeGreaterThanOrEqualTo(1, "the fact sits in Scheduling's own table, where the claim looks");

            var stored = await context.Set<OutboxMessage>()
                .AsNoTracking()
                .SingleAsync(message => message.Payload.Contains(fact.TrainingSessionId.ToString()));
            stored.Name.Should().Be("TrainingSessionCanceled");
            stored.ProcessedOnUtc.Should().NotBeNull("a fact no consumer is registered for in this suite is settled at once");
        }
    }
}
