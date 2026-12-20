using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Updates an open attendance sheet when its occurrence moves.
/// </summary>
/// <remarks>
/// The new schedule governs recording, closing and presumption. Existing marks stay on
/// the sheet (ADR 0150). The same transaction saves the occurrence and the sheet (ADR 0002).
/// A sheet opened later picks up the new schedule directly from the occurrence.
/// </remarks>
/// <param name="sheetRepository">Where the occurrence's sheet is found and staged.</param>
public sealed class RescheduleTheSheetWhenTrainingOccurrenceRescheduledDomainEventHandler(
    IAttendanceSheetRepository sheetRepository)
    : IDomainEventHandler<TrainingOccurrenceRescheduledDomainEvent>
{
    /// <summary>
    /// Runs the reaction.
    /// </summary>
    /// <param name="notification">The event that was raised.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async ValueTask Handle(TrainingOccurrenceRescheduledDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var sheet = await sheetRepository.GetByOccurrenceAsync(notification.TrainingOccurrenceId, cancellationToken);

        if (sheet is null)
        {
            return;
        }

        sheet.Reschedule(notification.NewSchedule).Switch(
            () => sheetRepository.Update(sheet),
            errors => throw new InvalidOperationException(
                $"The sheet of an occurrence that moved refused its new schedule: {string.Join(", ", errors.Select(error => error.ErrorCode))}."));
    }
}
