using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Moves the attendance sheet of a day with the day, when the day is rescheduled after its sheet
/// was opened.
/// </summary>
/// <remarks>
/// <para>
/// A sheet keeps the schedule of its day, because closing it and presuming it are judged on the
/// day's end. A day under way can still be moved for an unforeseen reason, once its trainer has
/// opened its sheet, and a sheet left on the former schedule would let the day be closed, or
/// presumed, against an end it no longer has (ADR 0150). The marks already taken stay.
/// </para>
/// <para>
/// A day nobody opened has no sheet, and nothing is done: the sheet opened later copies the day as
/// it is then. It saves nothing: the save that rescheduled the day writes the sheet with it
/// (ADR 0002).
/// </para>
/// </remarks>
/// <param name="sheetRepository">Where the day's sheet is found and staged.</param>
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
                $"The sheet of a day that moved refused its new schedule: {string.Join(", ", errors.Select(error => error.ErrorCode))}."));
    }
}
