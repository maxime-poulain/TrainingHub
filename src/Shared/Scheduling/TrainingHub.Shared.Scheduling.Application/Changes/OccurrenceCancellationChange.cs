using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>One class the organizer confirmed will not take place, and why.</summary>
/// <param name="TrainingSessionId">The published session.</param>
/// <param name="OccurrenceId">The class to call off.</param>
/// <param name="ExpectedStart">The start the organizer was shown when they confirmed.</param>
/// <param name="Cause">One of the causes a trainer may give.</param>
/// <param name="Note">What they add for the organizers alone, or <see langword="null"/>.</param>
public sealed record CancelOccurrenceRequest(
    Guid TrainingSessionId, Guid OccurrenceId, DateTimeOffset ExpectedStart, string Cause, string? Note);

/// <summary>
/// Calls off one occurrence of a published session and frees its trainer in one save, whichever
/// stack asks (ADR 0194).
/// </summary>
public sealed class OccurrenceCancellationChange(
    ITrainingSessionRepository sessions,
    ITrainerCalendarRepository calendars,
    IAttendanceSheetRepository sheets,
    ICurrentUserService caller,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>
    /// Cancels the occurrence the caller was shown. The administration endpoint alone can act on
    /// another trainer's session.
    /// </summary>
    /// <param name="request">The class, the start that was confirmed, the cause and the note.</param>
    /// <param name="administration">Whether the administration asks.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>
    /// Success, or a refusal: no such session or occurrence for this caller, an occurrence that
    /// changed or was canceled since it was read, a cause no trainer may give, or the session's own
    /// refusal.
    /// </returns>
    public async Task<Result> CancelAsync(CancelOccurrenceRequest request, bool administration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.TrainingSessionId == Guid.Empty || request.OccurrenceId == Guid.Empty || request.ExpectedStart == default)
        {
            return Missing();
        }

        var session = await sessions.GetPublishedAsync(TrainingSessionId.Create(request.TrainingSessionId), cancellationToken);
        if (session is null || (!administration && session.TrainerId.Value != caller.TrainerId))
        {
            return Missing();
        }

        var id = TrainingOccurrenceId.Create(request.OccurrenceId);
        if (session.CanceledOccurrences.Any(canceled => canceled.TrainingOccurrenceId == id))
        {
            return Changed();
        }

        var slot = session.Occurrences.SingleOrDefault(item => item.Id == id);
        if (slot is null)
        {
            return Missing();
        }

        var teacher = slot.ReplacementTrainerId ?? session.TrainerId;
        var calendar = await calendars.GetByTrainerIdAsync(teacher, cancellationToken);
        if (calendar is null || slot.Schedule.StartsAt != request.ExpectedStart)
        {
            return Changed();
        }

        var notGiven = (await sheets.GetBySessionAsync(session.Id, cancellationToken))
            .Where(sheet => sheet.Outcome?.Kind == OccurrenceOutcome.NotGivenName)
            .Select(sheet => sheet.TrainingOccurrenceId)
            .ToList();

        var result = SessionCancellationFactory
            .ByTheTrainer(request.Cause, request.Note, UserId.Create(caller.UserId), clock.GetUtcNow())
            .Match(
                cancellation => TrainingSessionPlanningDomainService.CancelOccurrence(session, calendar, id, cancellation, notGiven),
                Result.Failure);

        return await result.MatchAsync(async () =>
        {
            calendars.Update(calendar);
            sessions.Update(session);
            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return Result.Success();
            }
            catch (ConcurrencyConflictException)
            {
                return Changed();
            }
        }, Result.FailureAsync);
    }

    private static Result Missing() => Result.Failure(ErrorCodes.NotFound, "Class not found.");

    private static Result Changed() => Result.Failure(ErrorCodes.ConcurrencyConflict,
        "This class changed since it was read. Read it again before canceling it.");
}
