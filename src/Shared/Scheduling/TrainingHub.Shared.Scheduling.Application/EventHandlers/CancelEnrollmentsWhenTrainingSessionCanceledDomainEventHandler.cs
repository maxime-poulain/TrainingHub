using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Ends with a canceled session every enrollment that still held a seat in it.
/// </summary>
/// <remarks>
/// <para>
/// In the transaction that canceled the session, not after it (ADR 0002, ADR 0135): every road to a
/// cancellation goes through <c>TrainingSession.Cancel</c>, the trainer's, the settlement's
/// and the consumers' of the catalog's facts alike, so this one reaction covers them all, and no
/// instant exists at which the session is canceled and its enrollments are not. It saves nothing:
/// the save that canceled the session writes the enrollments with it.
/// </para>
/// <para>
/// The session is read back from the unit of work that is saving it, so the instance is the one
/// that was canceled, through a question of its own rather than the trainer's (ADR 0122). A
/// refusal would mean a session the event calls canceled is not, which is a defect, and it aborts
/// the save rather than leave a participant holding a seat in nothing.
/// </para>
/// </remarks>
public sealed class CancelEnrollmentsWhenTrainingSessionCanceledDomainEventHandler(
    ITrainingSessionRepository sessionRepository,
    IEnrollmentRepository enrollmentRepository)
    : IDomainEventHandler<TrainingSessionCanceledDomainEvent>
{
    /// <summary>
    /// Runs the reaction.
    /// </summary>
    /// <param name="notification">The event that was raised.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async ValueTask Handle(TrainingSessionCanceledDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var session = await sessionRepository.GetCanceledAsync(notification.TrainingSessionId, cancellationToken)
                      ?? throw new InvalidOperationException(
                          $"The session {notification.TrainingSessionId.Value} is said to be canceled and is not.");

        foreach (var enrollment in await enrollmentRepository.GetConfirmedBySessionAsync(session.Id, cancellationToken))
        {
            EnrollmentDomainService.CancelWithItsSession(session, enrollment).Switch(
                () => enrollmentRepository.Update(enrollment),
                errors => throw new InvalidOperationException(
                    $"An enrollment refused to end with its canceled session: {string.Join(", ", errors.Select(error => error.ErrorCode))}."));
        }
    }
}
