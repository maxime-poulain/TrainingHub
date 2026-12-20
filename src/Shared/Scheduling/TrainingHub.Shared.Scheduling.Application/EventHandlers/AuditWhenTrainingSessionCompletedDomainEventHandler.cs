using Microsoft.Extensions.Logging;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Writes an audit trail entry when a session becomes completed.
/// </summary>
/// <remarks>
/// This entry records settlement independently of the participant notice (ADR 0180).
/// </remarks>
public sealed class AuditWhenTrainingSessionCompletedDomainEventHandler(
    ILogger<AuditWhenTrainingSessionCompletedDomainEventHandler> logger)
    : IDomainEventHandler<TrainingSessionCompletedDomainEvent>
{
    /// <summary>
    /// Runs the reaction.
    /// </summary>
    /// <param name="notification">The event that was raised.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public ValueTask Handle(TrainingSessionCompletedDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        logger.LogInformation(
            "Training session {TrainingSessionId} is completed. Every occurrence has an outcome.",
            notification.TrainingSessionId.Value);

        return ValueTask.CompletedTask;
    }
}
