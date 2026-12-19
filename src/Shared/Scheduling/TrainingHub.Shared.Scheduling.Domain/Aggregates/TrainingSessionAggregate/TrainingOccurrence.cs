using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>
/// One sitting of a training session: a schedule, the history of how that schedule moved, and the
/// seats taken that day.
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

    /// <summary>
    /// The start of the first sitting moved while under way, if any. An earlier slot moved
    /// before anyone could attend has no bearing on withdrawal or seats (ADR 0162).
    /// </summary>
    public DateTimeOffset? InterruptedStart => _reschedules
        .Find(move => move.RescheduledAt >= move.PreviousSchedule.StartsAt)?.PreviousSchedule.StartsAt;

    /// <summary>
    /// The original start once a sitting has begun, otherwise the currently planned start.
    /// </summary>
    public DateTimeOffset FirstStart => InterruptedStart ?? Schedule.StartsAt;

    /// <summary>
    /// The seats taken for this occurrence, in the room and remotely.
    /// </summary>
    /// <remarks>
    /// A participant enrolls in a kind of seat for the whole session and may then change it for
    /// one day, so the room is not equally full every day: this count is the day's own, and it is
    /// the one the room's capacity is held against (ADR 0142).
    /// </remarks>
    public SeatOccupancy Occupancy { get; private set; } = SeatOccupancy.Empty;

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
    /// <remarks>
    /// It takes the trace already built, so it cannot refuse: the session builds it, asks the
    /// trainer's calendar, and only then moves the occurrence (ADR 0117).
    /// </remarks>
    internal void Reschedule(OccurrenceReschedule reschedule)
    {
        _reschedules.Add(reschedule);
        Schedule = reschedule.NewSchedule;
    }

    /// <summary>
    /// Counts one more seat of a kind that day, for a participant who enrolls.
    /// </summary>
    internal void TakeSeat(DeliveryChoice choice) => Occupancy = Occupancy.WithOneMore(choice);

    /// <summary>
    /// Counts one seat of a kind fewer that day, for a participant who gives theirs back.
    /// </summary>
    internal void GiveSeatBack(DeliveryChoice choice) => Occupancy = Occupancy.WithOneFewer(choice);

    /// <summary>
    /// Counts one participant in the other kind of seat that day.
    /// </summary>
    internal void MoveSeat(DeliveryChoice from, DeliveryChoice to) => Occupancy = Occupancy.WithOneMoved(from, to);
}
