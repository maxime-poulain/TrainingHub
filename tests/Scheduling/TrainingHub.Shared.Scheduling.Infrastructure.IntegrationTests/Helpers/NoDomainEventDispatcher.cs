using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;

/// <summary>
/// The dispatcher of a suite that hosts no handler: it accepts every batch and delivers none.
/// </summary>
/// <remarks>
/// The production interceptor asks for a dispatcher, and the production one is Mediator's, which a
/// host generates. Nothing here observes an event, so nothing here needs it delivered.
/// </remarks>
internal sealed class NoDomainEventDispatcher : IDomainEventDispatcher
{
    /// <inheritdoc />
    public Task DispatchAsync(
        IReadOnlyCollection<IDomainEvent> domainEvents,
        CancellationToken cancellationToken = default) => Task.CompletedTask;
}
