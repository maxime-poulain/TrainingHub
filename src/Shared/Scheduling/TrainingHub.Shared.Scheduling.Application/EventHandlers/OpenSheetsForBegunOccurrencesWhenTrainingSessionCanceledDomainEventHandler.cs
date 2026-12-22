using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Keeps a sheet for every occurrence that had begun by the cancellation. A finished occurrence can still be
/// attested. An occurrence cut short gets an explicit outcome even if nobody had opened its sheet yet.
/// </summary>
/// <remarks>
/// The session, the canceled enrollments and these sheets commit together. The roster therefore
/// accepts a participant on either side of the transition from confirmed to canceled (ADR 0162).
/// </remarks>
public sealed class OpenSheetsForBegunOccurrencesWhenTrainingSessionCanceledDomainEventHandler(
    ITrainingSessionRepository sessionRepository,
    IEnrollmentRepository enrollmentRepository,
    IAttendanceSheetRepository sheetRepository,
    IMakeUpRepository makeUpRepository,
    ITrainerCalendarRepository? calendars = null)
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
        foreach (var trainer in session.Occurrences.Select(item => item.ReplacementTrainerId).OfType<TrainerId>().Distinct())
        {
            ArgumentNullException.ThrowIfNull(calendars);
            var calendar = await calendars.GetByTrainerIdAsync(trainer, cancellationToken)
                ?? throw new InvalidOperationException("The assigned trainer has no calendar.");
            TrainingSessionPlanningDomainService.ReleaseReplacement(session, calendar).Switch(
                () => calendars.Update(calendar),
                errors => throw Refused(errors));
        }

        var canceledAt = session.Cancellation!.CanceledAt;
        var opened = (await sheetRepository.GetBySessionAsync(session.Id, cancellationToken))
            .ToDictionary(sheet => sheet.TrainingOccurrenceId);
        IReadOnlyList<Enrollment>? enrollments = null;
        IReadOnlyList<MakeUp>? makeUps = null;

        foreach (var occurrence in session.Occurrences.Where(candidate => !candidate.NeedsReplacement && candidate.FirstStart <= canceledAt))
        {
            if (opened.TryGetValue(occurrence.Id, out var sheet))
            {
                if (occurrence.Schedule.EndsAt > canceledAt)
                {
                    sheet.Interrupt(session).Switch(
                        () => sheetRepository.Update(sheet),
                        errors => throw Refused(errors));
                }

                continue;
            }

            enrollments ??= await enrollmentRepository.GetParticipantsBySessionAsync(session.Id, cancellationToken);
            makeUps ??= await makeUpRepository.GetByHostSessionAsync(session.Id, cancellationToken);
            sheetRepository.Add(AttendanceSheet.Open(session, occurrence.Id, enrollments, canceledAt, makeUps).Match(
                created => created,
                errors => throw Refused(errors)));
        }
    }

    private static InvalidOperationException Refused(IReadOnlyErrorCollection errors) =>
        new($"An occurrence of the canceled session refused its sheet: {string.Join(", ", errors.Select(error => error.ErrorCode))}.");
}
