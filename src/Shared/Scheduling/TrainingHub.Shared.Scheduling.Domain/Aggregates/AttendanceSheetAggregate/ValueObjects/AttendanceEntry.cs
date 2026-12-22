using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>
/// One line of an attendance sheet: an enrollment that held a seat for the occurrence, the seat it held,
/// and what the trainer recorded of it.
/// </summary>
/// <remarks>
/// The participant is named by the enrollment, which outlives an erased account (ENR-20). The seat
/// is the one held for that occurrence, read when the sheet was opened (ADR 0142).
/// </remarks>
public sealed class AttendanceEntry : ValueObject
{
    /// <summary>The enrollment the line is about.</summary>
    public EnrollmentId EnrollmentId { get; private init; }

    /// <summary>The kind of seat the enrollment held for that occurrence.</summary>
    public DeliveryChoice Seat { get; private init; }

    /// <summary>The current mark.</summary>
    public AttendanceMark Mark { get; private init; }

    /// <summary>Every change after the initial mark, in write order.</summary>
    public IReadOnlyList<AttendanceCorrection> Corrections { get; private init; }

    /// <summary>Only an administrator can revise an administrative correction.</summary>
    public bool IsMarkLocked => Corrections.Count > 0 && Corrections[^1].IsAdministrative;

    /// <summary>The trainer's private observations, in write order.</summary>
    public IReadOnlyList<AttendanceObservation> Observations { get; private init; }

    /// <summary>Evidence revisions in write order, including superseded values.</summary>
    public IReadOnlyList<AttendanceTime> Times { get; private init; }

    /// <summary>Only evidence for the current schedule and an attendee can support a duration.</summary>
    public int? AttendedMinutes(OccurrenceSchedule schedule, OccurrenceOutcome? outcome)
        => (Mark == AttendanceMark.Present || Mark == AttendanceMark.Late)
           && outcome?.Kind is null or OccurrenceOutcome.GivenName
           && Times.Count > 0 && Times[^1].Schedule == schedule ? Times[^1].Minutes : null;

    private AttendanceEntry(EnrollmentId enrollmentId, DeliveryChoice seat, AttendanceMark mark,
        IReadOnlyList<AttendanceCorrection> corrections, IReadOnlyList<AttendanceObservation> observations,
        IReadOnlyList<AttendanceTime> times)
    {
        EnrollmentId = enrollmentId;
        Seat = seat;
        Mark = mark;
        Corrections = corrections;
        Observations = observations;
        Times = times;
    }

    /// <summary>
    /// Starts a line with nothing recorded.
    /// </summary>
    /// <param name="enrollmentId">The enrollment.</param>
    /// <param name="seat">The seat it holds for the occurrence.</param>
    /// <returns>The line.</returns>
    public static AttendanceEntry Begin(EnrollmentId enrollmentId, DeliveryChoice seat)
    {
        ArgumentNullException.ThrowIfNull(enrollmentId);
        ArgumentNullException.ThrowIfNull(seat);

        return new AttendanceEntry(enrollmentId, seat, AttendanceMark.NotRecorded, [], [], []);
    }

    /// <summary>
    /// Builds a line from its parts, the way a store holds them.
    /// </summary>
    /// <param name="enrollmentId">The enrollment.</param>
    /// <param name="seat">The seat.</param>
    /// <param name="markName">The name of the mark the line was left with.</param>
    /// <param name="corrections">The recorded changes, absent on older sheets.</param>
    /// <param name="observations">The trainer's observations, absent on older sheets.</param>
    /// <param name="times">Observed attendance revisions.</param>
    /// <returns>The line or the reason its recorded history is invalid.</returns>
    public static Result<AttendanceEntry> Create(EnrollmentId enrollmentId, DeliveryChoice seat, string markName,
        IReadOnlyList<AttendanceCorrection>? corrections = null, IReadOnlyList<AttendanceObservation>? observations = null,
        IReadOnlyList<AttendanceTime>? times = null)
    {
        ArgumentNullException.ThrowIfNull(enrollmentId);
        ArgumentNullException.ThrowIfNull(seat);

        return AttendanceMark.Parse(markName).Bind(mark =>
        {
            var expected = mark;
            foreach (var correction in (corrections ?? []).Reverse())
            {
                if (correction.NewMark != expected)
                {
                    return Result<AttendanceEntry>.Failure(AttendanceSheetErrorCodes.InvalidCorrection,
                        "The correction history does not match the recorded mark.");
                }

                expected = correction.PreviousMark;
            }

            return mark == AttendanceMark.NotRecorded && (observations is { Count: > 0 } || times is { Count: > 0 })
                ? MissingMark()
                : Result<AttendanceEntry>.Success(new AttendanceEntry(enrollmentId, seat, mark,
                    Array.AsReadOnly(corrections?.ToArray() ?? []), Array.AsReadOnly(observations?.ToArray() ?? []),
                    Array.AsReadOnly(times?.ToArray() ?? [])));
        });
    }

    internal Result<AttendanceEntry> WithMark(AttendanceMark mark, UserId author, DateTimeOffset now)
    {
        if (mark == AttendanceMark.NotRecorded)
        {
            return Result<AttendanceEntry>.Failure(AttendanceSheetErrorCodes.UnknownMark, "Choose Present, Late or Absent.");
        }

        if (mark == Mark)
        {
            return Result<AttendanceEntry>.Success(this);
        }

        if (IsMarkLocked)
        {
            return Result<AttendanceEntry>.Failure(AttendanceSheetErrorCodes.MarkLocked,
                "Only an administrator can change this mark.");
        }

        return Mark == AttendanceMark.NotRecorded
            ? Result<AttendanceEntry>.Success(new AttendanceEntry(EnrollmentId, Seat, mark, Corrections, Observations, Times))
            : WithCorrection(mark, author, now, null);
    }

    internal Result<AttendanceEntry> WithCorrection(AttendanceMark mark, UserId author, DateTimeOffset now,
        AttendanceCorrectionReason? reason)
        => AttendanceCorrection.Create(Mark, mark, author, now, reason).Bind(correction =>
                Result<AttendanceEntry>.Success(new AttendanceEntry(EnrollmentId, Seat, mark,
                    Array.AsReadOnly<AttendanceCorrection>([.. Corrections, correction]), Observations, Times)));

    internal Result<AttendanceEntry> WithTime(AttendanceTime time, int expectedRevision)
    {
        if (expectedRevision != Times.Count)
        {
            return Result<AttendanceEntry>.Failure(ErrorCodes.ConcurrencyConflict,
                "Review the latest attendance times before changing them.");
        }

        if (Mark != AttendanceMark.Present && Mark != AttendanceMark.Late)
        {
            return Result<AttendanceEntry>.Failure(AttendanceSheetErrorCodes.AttendanceRequired,
                "Record a present or late mark before recording times.");
        }

        if (time.Reason is null && (IsMarkLocked || (Times.Count > 0 && Times[^1].Reason is not null)))
        {
            return Result<AttendanceEntry>.Failure(AttendanceSheetErrorCodes.MarkLocked,
                "Only an administrator can revise this entry.");
        }

        if (Times.Count == 0 && (time.Reason is not null || time.Visits.Count == 0))
        {
            return Result<AttendanceEntry>.Failure(AttendanceSheetErrorCodes.InvalidAttendanceTime,
                "The trainer must record an arrival or departure first.");
        }

        return Result<AttendanceEntry>.Success(Times.Count > 0 && Times[^1].SameEvidence(time)
            ? this
            : new AttendanceEntry(EnrollmentId, Seat, Mark, Corrections, Observations,
                Array.AsReadOnly<AttendanceTime>([.. Times, time])));
    }

    internal AttendanceEntry WithoutObservations()
        => Observations.Count == 0 ? this : new AttendanceEntry(EnrollmentId, Seat, Mark, Corrections, [], Times);

    internal Result<AttendanceEntry> WithObservation(string text, DateTimeOffset now)
        => Mark == AttendanceMark.NotRecorded
            ? MissingMark()
            : AttendanceObservation.Create(text, now).Bind(observation =>
                Result<AttendanceEntry>.Success(Observations.Count > 0 && Observations[^1].Text == observation.Text
                    ? this
                    : new AttendanceEntry(EnrollmentId, Seat, Mark, Corrections,
                        Array.AsReadOnly<AttendanceObservation>([.. Observations, observation]), Times)));

    private static Result<AttendanceEntry> MissingMark()
        => Result<AttendanceEntry>.Failure(AttendanceSheetErrorCodes.MarkRequired,
            "Record attendance before adding an observation.");

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return EnrollmentId;
        yield return Seat;
        yield return Mark;
        foreach (var correction in Corrections)
        {
            yield return correction;
        }

        foreach (var time in Times)
        {
            yield return time;
        }

        foreach (var observation in Observations)
        {
            yield return observation;
        }
    }
}
