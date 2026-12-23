using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>
/// One occurrence of a training session, with its own schedule, reschedules and seat counts.
/// </summary>
/// <remarks>
/// An entity inside the <see cref="TrainingSession"/> aggregate, and never reached except through
/// it. It has an identity because a reschedule, an attendance sheet and the trainer's calendar all
/// have to name <em>this</em> occurrence after its date changed; it has no behavior a caller can
/// reach, because every rule about moving it needs the session's other occurrences, its status or
/// its enrollments, and only the root knows those.
/// </remarks>
public sealed class TrainingOccurrence : Entity<TrainingOccurrenceId>
{
    private readonly List<OccurrenceReschedule> _reschedules = [];
    private readonly List<VenueChange> _venueChanges = [];

    /// <summary>
    /// When the occurrence takes place, as currently planned.
    /// </summary>
    public OccurrenceSchedule Schedule { get; private set; } = null!;

    /// <summary>The colleague who accepted responsibility for this occurrence, if any (#256).</summary>
    public TrainerId? ReplacementTrainerId { get; private set; }

    /// <summary>Teaching is on hold pending consent from a colleague or a new appointment.</summary>
    public bool NeedsReplacement { get; private set; }

    /// <summary>When the current appointment was called off without a new date.</summary>
    public DateTimeOffset? PostponedAt { get; private set; }

    /// <summary>
    /// Whether the occurrence was called off and awaits a new date. Its schedule is then a former
    /// slot, kept as a reference: an appointment no longer (ADR 0186).
    /// </summary>
    public bool AwaitsNewDate => PostponedAt is not null;

    /// <summary>Prevent teaching until a colleague accepts.</summary>
    internal void RequestReplacement() => NeedsReplacement = true;

    /// <summary>The former assignment ends with the appointment it covered.</summary>
    internal void Postpone(DateTimeOffset now)
    {
        NeedsReplacement = true;
        ReplacementTrainerId = null;
        PostponedAt = now;
    }

    /// <summary>Apply a confirmed assignment or return the class to its principal trainer.</summary>
    internal void AssignTo(TrainerId? trainerId)
    {
        ReplacementTrainerId = trainerId;
        NeedsReplacement = false;
        PostponedAt = null;
    }

    /// <summary>
    /// Every reschedule this occurrence went through, oldest first. Read-only, and it only grows.
    /// </summary>
    public IReadOnlyCollection<OccurrenceReschedule> Reschedules => _reschedules.AsReadOnly();

    /// <summary>
    /// When this occurrence first began, if it was later moved. An earlier slot moved
    /// before anyone could attend has no bearing on withdrawal or seats (ADR 0162).
    /// </summary>
    public DateTimeOffset? InterruptedStart => _reschedules
        .Find(move => move.PostponedAt is null && move.RescheduledAt >= move.PreviousSchedule.StartsAt)?.PreviousSchedule.StartsAt;

    /// <summary>
    /// The first start already reached, or the current scheduled start if it has yet to begin.
    /// </summary>
    public DateTimeOffset FirstStart => InterruptedStart ?? Schedule.StartsAt;

    /// <summary>
    /// The seats taken for this occurrence, in the room and remotely.
    /// </summary>
    /// <remarks>
    /// A participant enrolls in a kind of seat for the whole session and may then change it for
    /// one occurrence. The room must have enough seats for each occurrence (ADR 0142). The guests who
    /// make up a class there are counted too, from the proposal on (ADR 0211).
    /// </remarks>
    public OccurrenceOccupancy Occupancy { get; private set; } = OccurrenceOccupancy.Empty;

    private TrainingOccurrence(TrainingOccurrenceId id) : base(id)
    {
    }

    /// <summary>
    /// The places this occurrence was moved to, oldest first (ADR 0195).
    /// </summary>
    public IReadOnlyCollection<VenueChange> VenueChanges => _venueChanges.AsReadOnly();

    /// <summary>
    /// Where this occurrence is held instead of its session's own place, or <see langword="null"/>
    /// while it never moved.
    /// </summary>
    public OccurrenceVenue? ReplacementVenue => _venueChanges.Count == 0 ? null : _venueChanges[^1].NewVenue;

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
    /// Replaces the schedule by an ordinary edit, which leaves no trace: nobody had enrolled yet, and a
    /// published occurrence had not begun.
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
    /// Counts one more seat of a kind for that occurrence, for a participant who enrolls.
    /// </summary>
    internal void TakeSeat(DeliveryChoice choice) => Occupancy = Occupancy.WithOneMore(choice);

    /// <summary>
    /// Counts one seat of a kind fewer for that occurrence, for a participant who gives theirs back.
    /// </summary>
    internal void GiveSeatBack(DeliveryChoice choice) => Occupancy = Occupancy.WithOneFewer(choice);

    /// <summary>
    /// Counts one participant in the other kind of seat for that occurrence.
    /// </summary>
    internal void MoveSeat(DeliveryChoice from, DeliveryChoice to) => Occupancy = Occupancy.WithOneMoved(from, to);

    /// <summary>
    /// Counts a seat for a participant of another session, who comes for that occurrence alone.
    /// </summary>
    internal void SeatAGuest(DeliveryChoice choice) => Occupancy = Occupancy.WithAGuest(choice);

    /// <summary>
    /// Counts a guest's seat no longer.
    /// </summary>
    internal void ReleaseAGuest(DeliveryChoice choice) => Occupancy = Occupancy.WithoutAGuest(choice);

    /// <summary>
    /// Holds the occurrence in another place, and keeps the trace of it.
    /// </summary>
    /// <param name="change">The move, already checked by the session.</param>
    internal void ChangeVenue(VenueChange change) => _venueChanges.Add(change);
}
