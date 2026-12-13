using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>
/// One sitting of a training session: a schedule, and the history of how that schedule moved.
/// </summary>
/// <remarks>
/// An entity inside the <see cref="TrainingSession"/> aggregate, and never reached except through
/// it. It has an identity because a reschedule, an attendance sheet and the trainer's calendar all
/// have to name <em>this</em> sitting after its date changed; it has no behavior a caller can
/// reach, because every rule about moving it needs the session's other occurrences, its status or
/// its enrollments, and only the root knows those.
/// </remarks>
public sealed class TrainingOccurrence : Entity<TrainingOccurrenceId>
{
    private readonly List<OccurrenceReschedule> _reschedules = [];

    /// <summary>
    /// When the occurrence takes place, as currently planned.
    /// </summary>
    public OccurrenceSchedule Schedule { get; private set; } = null!;

    /// <summary>
    /// Every reschedule this occurrence went through, oldest first. Read-only, and it only grows.
    /// </summary>
    public IReadOnlyCollection<OccurrenceReschedule> Reschedules => _reschedules.AsReadOnly();

    private TrainingOccurrence(TrainingOccurrenceId id) : base(id)
    {
    }

    /// <summary>
    /// Plans a new occurrence, with no history yet.
    /// </summary>
    /// <remarks>
    /// The one constructor names the identifier alone, like every aggregate root's: the schedule
    /// is set here, by the only caller there is, and the same constructor serves a read from the
    /// store, which sets the schedule in its turn.
    /// </remarks>
    internal static TrainingOccurrence Plan(TrainingOccurrenceId id, OccurrenceSchedule schedule)
        => new(id) { Schedule = schedule };

    /// <summary>
    /// Replaces the schedule by an ordinary edit, which leaves no trace: nobody had enrolled yet.
    /// </summary>
    internal void ChangeSchedule(OccurrenceSchedule schedule) => Schedule = schedule;

    /// <summary>
    /// Moves the occurrence and keeps the trace of it.
    /// </summary>
    internal Result Reschedule(
        OccurrenceSchedule newSchedule,
        RescheduleReason reason,
        UserId rescheduledBy,
        DateTimeOffset rescheduledAt,
        RescheduleNote? note)
        => OccurrenceReschedule.Create(Schedule, newSchedule, reason, rescheduledBy, rescheduledAt, note)
            .Match(
                reschedule =>
                {
                    _reschedules.Add(reschedule);
                    Schedule = newSchedule;

                    return Result.Success();
                },
                Result.Failure);
}
