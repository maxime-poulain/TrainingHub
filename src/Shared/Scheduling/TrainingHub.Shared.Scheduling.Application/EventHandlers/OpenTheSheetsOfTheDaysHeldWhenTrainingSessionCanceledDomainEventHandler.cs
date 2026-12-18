using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Opens, for each day of a canceled session that ended before it was canceled, the sheet that
/// will carry its outcome.
/// </summary>
/// <remarks>
/// <para>
/// A canceled session never becomes completed, yet the days it held keep an outcome, attested or
/// presumed, because the refund rules will read it (ADR 0145). The days it never held have none. Which
/// is which depends on the instant of the cancellation, which no query over the days can read, so the
/// session is asked at the moment it is canceled, in the transaction that canceled it (ADR 0002): the
/// sheets it opens are the ones the worker then finds open and presumes.
/// </para>
/// <para>
/// Nobody is left on a sheet nobody could mark, and a sheet is opened even for a session nobody
/// joined, so every held day has the same fact. A day whose trainer opened its sheet while it was
/// under way keeps that sheet, marks and all, and is not given a second one. It saves nothing: the save that canceled the session
/// writes the sheets with it.
/// </para>
/// </remarks>
public sealed class OpenTheSheetsOfTheDaysHeldWhenTrainingSessionCanceledDomainEventHandler(
    ITrainingSessionRepository sessionRepository,
    IEnrollmentRepository enrollmentRepository,
    IAttendanceSheetRepository sheetRepository)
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
        var canceledAt = session.Cancellation!.CanceledAt;
        var alreadyOpened = (await sheetRepository.GetBySessionAsync(session.Id, cancellationToken))
            .Select(sheet => sheet.TrainingOccurrenceId)
            .ToHashSet();
        var heldDays = session.Occurrences
            .Where(day => day.Schedule.EndsAt <= canceledAt && !alreadyOpened.Contains(day.Id))
            .ToList();

        if (heldDays.Count == 0)
        {
            return;
        }

        var enrollments = await enrollmentRepository.GetParticipantsBySessionAsync(session.Id, cancellationToken);

        foreach (var day in heldDays)
        {
            // The sheet is opened as of the end of the day it is for: the day is behind, and the
            // delay of the presumption is the worker's to wait for.
            sheetRepository.Add(AttendanceSheet.Open(session, day.Id, enrollments, day.Schedule.EndsAt).Match(
                sheet => sheet,
                errors => throw new InvalidOperationException(
                    $"A day the canceled session held refused its sheet: {string.Join(", ", errors.Select(error => error.ErrorCode))}.")));
        }
    }
}
