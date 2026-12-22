using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>
/// A replacement of the mark on one entry. The reason stays private. Only an administrative one may
/// replace a missing mark, when it answers the participant's request (ADR 0198).
/// </summary>
public sealed class AttendanceCorrection : ValueObject
{
    /// <summary>The mark being replaced.</summary>
    public AttendanceMark PreviousMark { get; private init; }

    /// <summary>The replacement mark.</summary>
    public AttendanceMark NewMark { get; private init; }

    /// <summary>The account that made the correction.</summary>
    public UserId Author { get; private init; }

    /// <summary>Whether this correction requires a private justification.</summary>
    public bool IsAdministrative => Reason is not null;

    /// <summary>Only administrative corrections carry a private reason.</summary>
    public AttendanceCorrectionReason? Reason { get; private init; }

    /// <summary>When the change was made.</summary>
    public DateTimeOffset CorrectedAt { get; private init; }

    internal const string MustReplaceARecordedMark = "A correction must replace a recorded mark with a different recorded mark.";

    private AttendanceCorrection(AttendanceMark previousMark, AttendanceMark newMark, UserId author,
        DateTimeOffset correctedAt, AttendanceCorrectionReason? reason)
    {
        PreviousMark = previousMark;
        NewMark = newMark;
        Author = author;
        Reason = reason;
        CorrectedAt = correctedAt;
    }

    /// <summary>Restore a correction, rejecting an inconsistent correction type and reason.</summary>
    public static Result<AttendanceCorrection> Restore(AttendanceMark previousMark, AttendanceMark newMark,
        UserId author, DateTimeOffset correctedAt, bool isAdministrative, AttendanceCorrectionReason? reason)
        => isAdministrative == (reason is not null)
            ? Create(previousMark, newMark, author, correctedAt, reason)
            : Result<AttendanceCorrection>.Failure(AttendanceSheetErrorCodes.InvalidCorrection,
                "An administrative correction carries a reason, and only an administrative one does.");

    /// <summary>
    /// Replace a mark, retaining the mandatory reason for an administrative correction. A trainer's first
    /// mark is not a correction, so replacing a missing one takes a reason.
    /// </summary>
    public static Result<AttendanceCorrection> Create(AttendanceMark previousMark, AttendanceMark newMark,
        UserId author, DateTimeOffset correctedAt, AttendanceCorrectionReason? reason = null)
    {
        ArgumentNullException.ThrowIfNull(previousMark);
        ArgumentNullException.ThrowIfNull(newMark);
        ArgumentNullException.ThrowIfNull(author);

        if (previousMark == newMark || newMark == AttendanceMark.NotRecorded
            || (previousMark == AttendanceMark.NotRecorded && reason is null))
        {
            return Result<AttendanceCorrection>.Failure(AttendanceSheetErrorCodes.InvalidCorrection, MustReplaceARecordedMark);
        }

        return Result<AttendanceCorrection>.Success(
            new AttendanceCorrection(previousMark, newMark, author, correctedAt.ToUniversalTime(), reason));
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return PreviousMark;
        yield return NewMark;
        yield return Author;
        yield return Reason;
        yield return CorrectedAt;
    }
}
