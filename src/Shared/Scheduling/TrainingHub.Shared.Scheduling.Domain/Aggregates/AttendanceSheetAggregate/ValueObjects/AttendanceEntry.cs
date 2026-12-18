using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>
/// One line of an attendance sheet: an enrollment that held a seat on the day, the seat it held,
/// and what the trainer recorded of it.
/// </summary>
/// <remarks>
/// The participant is named by the enrollment, which outlives an erased account (ENR-20). The seat
/// is the one held on that day, read when the sheet was opened (ADR 0142).
/// </remarks>
public sealed class AttendanceEntry : ValueObject
{
    /// <summary>The enrollment the line is about.</summary>
    public EnrollmentId EnrollmentId { get; private init; }

    /// <summary>The kind of seat the enrollment held on that day.</summary>
    public DeliveryChoice Seat { get; private init; }

    /// <summary>What the trainer recorded.</summary>
    public AttendanceMark Mark { get; private init; }

    private AttendanceEntry(EnrollmentId enrollmentId, DeliveryChoice seat, AttendanceMark mark)
    {
        EnrollmentId = enrollmentId;
        Seat = seat;
        Mark = mark;
    }

    /// <summary>
    /// Starts a line with nothing recorded.
    /// </summary>
    /// <param name="enrollmentId">The enrollment.</param>
    /// <param name="seat">The seat it holds on the day.</param>
    /// <returns>The line.</returns>
    public static AttendanceEntry Begin(EnrollmentId enrollmentId, DeliveryChoice seat)
    {
        ArgumentNullException.ThrowIfNull(enrollmentId);
        ArgumentNullException.ThrowIfNull(seat);

        return new AttendanceEntry(enrollmentId, seat, AttendanceMark.NotRecorded);
    }

    /// <summary>
    /// Builds a line from its parts, the way a store holds them.
    /// </summary>
    /// <param name="enrollmentId">The enrollment.</param>
    /// <param name="seat">The seat.</param>
    /// <param name="markName">The name of the mark the line was left with.</param>
    /// <returns>The line, or a refusal when the mark is none the sheet knows.</returns>
    public static Result<AttendanceEntry> Create(EnrollmentId enrollmentId, DeliveryChoice seat, string markName)
    {
        ArgumentNullException.ThrowIfNull(enrollmentId);
        ArgumentNullException.ThrowIfNull(seat);

        return AttendanceMark.Parse(markName).Bind(mark => Result<AttendanceEntry>.Success(new AttendanceEntry(enrollmentId, seat, mark)));
    }

    /// <summary>
    /// The same line with another mark.
    /// </summary>
    /// <param name="mark">The mark recorded.</param>
    /// <returns>The new line.</returns>
    public AttendanceEntry WithMark(AttendanceMark mark)
    {
        ArgumentNullException.ThrowIfNull(mark);

        return new AttendanceEntry(EnrollmentId, Seat, mark);
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return EnrollmentId;
        yield return Seat;
        yield return Mark;
    }
}
