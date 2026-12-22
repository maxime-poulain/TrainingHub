using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Deletes the accommodation requests of a session that is completed.
/// </summary>
/// <remarks>
/// Its enrollments stay confirmed, so nothing else would delete them: a canceled session ends its
/// enrollments, and each takes its request with it. In the transaction that completed the session
/// (ADR 0002), so no request survives it and none is lost if that save fails (ADR 0202).
/// </remarks>
public sealed class DeleteAccommodationRequestsWhenTrainingSessionCompletedDomainEventHandler(IEnrollmentRepository enrollments)
    : IDomainEventHandler<TrainingSessionCompletedDomainEvent>
{
    /// <summary>
    /// Runs the reaction.
    /// </summary>
    /// <param name="notification">The event that was raised.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async ValueTask Handle(TrainingSessionCompletedDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        foreach (var enrollment in await enrollments.GetWithAccommodationsBySessionAsync(notification.TrainingSessionId, cancellationToken))
        {
            enrollment.DeleteAccommodationRequest().Switch(
                () => enrollments.Update(enrollment),
                _ => throw new InvalidOperationException("An accommodation request outlived its completed session."));
        }
    }
}
