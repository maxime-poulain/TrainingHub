using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Factories;

/// <summary>
/// A reschedule as a trainer asks for it — the new schedule, the reason and the note — once its
/// parts are valid, for both stacks.
/// </summary>
/// <remarks>
/// Each part is asked of its own value object and every refusal is gathered, so a trainer who got
/// the hours and the reason wrong hears about both at once. Whether the occurrence may move is
/// not decided here: <see cref="ApplyTo"/> asks
/// <see cref="TrainingSessionPlanningDomainService.RescheduleOccurrence"/> (ADR 0117).
/// </remarks>
public sealed class RequestedReschedule
{
    private readonly OccurrenceSchedule _newSchedule;
    private readonly RescheduleReason _reason;
    private readonly RescheduleNote? _note;

    private RequestedReschedule(OccurrenceSchedule newSchedule, RescheduleReason reason, RescheduleNote? note)
    {
        _newSchedule = newSchedule;
        _reason = reason;
        _note = note;
    }

    /// <summary>
    /// Reads the reschedule a trainer asked for.
    /// </summary>
    /// <param name="day">The day the occurrence moves to, in Brussels.</param>
    /// <param name="startsAt">The time of day it starts, in Brussels.</param>
    /// <param name="endsAt">The time of day it ends, in Brussels.</param>
    /// <param name="reason">The name of the reason: <c>Planned</c> or <c>Unforeseen</c>.</param>
    /// <param name="note">What the trainer wrote, or <see langword="null"/> when nothing was.</param>
    /// <returns>The reschedule, or every refusal of its parts.</returns>
    public static Result<RequestedReschedule> Create(
        DateOnly day,
        TimeOnly startsAt,
        TimeOnly endsAt,
        string reason,
        string? note)
    {
        var errors = new ErrorCollection();
        OccurrenceSchedule? schedule = null;
        RescheduleReason? named = null;
        RescheduleNote? written = null;

        OccurrenceSchedule.CreateInBrusselsTime(day, startsAt, endsAt).Switch(value => schedule = value, errors.AddErrors);
        RescheduleReason.Create(reason).Switch(value => named = value, errors.AddErrors);

        if (note is not null)
        {
            RescheduleNote.Create(note).Switch(value => written = value, errors.AddErrors);
        }

        return errors.ToResult(schedule is null || named is null ? null! : new RequestedReschedule(schedule, named, written));
    }

    /// <summary>
    /// Asks the session and its trainer's calendar to move the occurrence.
    /// </summary>
    /// <param name="trainingSession">The session.</param>
    /// <param name="trainerCalendar">The calendar of the session's trainer.</param>
    /// <param name="occurrenceId">The occurrence to move.</param>
    /// <param name="rescheduledBy">The account recording the move.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or the rule that refused the move.</returns>
    public Result ApplyTo(
        TrainingSession trainingSession,
        TrainerCalendar trainerCalendar,
        TrainingOccurrenceId occurrenceId,
        UserId rescheduledBy,
        DateTimeOffset now)
        => TrainingSessionPlanningDomainService.RescheduleOccurrence(
            trainingSession, trainerCalendar, occurrenceId, _newSchedule, _reason, rescheduledBy, now, _note);
}
