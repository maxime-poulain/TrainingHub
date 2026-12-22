using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Closes the make-up of an absence the trainer or the administration corrected: the participant attended
/// after all (ADR 0200).
/// </summary>
/// <param name="makeUps">Where the open make-ups are found.</param>
/// <param name="sessions">Where the session that kept a place is found.</param>
/// <param name="clock">The server clock.</param>
public sealed class CloseMakeUpsWhenAbsenceCorrectedDomainEventHandler(
    IMakeUpRepository makeUps,
    ITrainingSessionRepository sessions,
    TimeProvider clock)
    : IDomainEventHandler<AbsenceCorrectedDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(AbsenceCorrectedDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var asked = await makeUps.GetByAbsenceAsync(notification.EnrollmentId, notification.TrainingOccurrenceId, cancellationToken);
        await MakeUpChange.CloseAsync(asked, makeUps, sessions, clock.GetUtcNow(), cancellationToken);
    }
}
