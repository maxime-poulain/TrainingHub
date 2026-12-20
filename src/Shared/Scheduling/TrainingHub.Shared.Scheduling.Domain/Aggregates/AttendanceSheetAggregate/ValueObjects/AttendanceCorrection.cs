using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>A replacement of a recorded mark on one entry. Only the role leaves the domain.</summary>
public sealed class AttendanceCorrection : ValueObject
{
    /// <summary>The mark being replaced.</summary>
    public AttendanceMark PreviousMark { get; private init; }

    /// <summary>The replacement mark.</summary>
    public AttendanceMark NewMark { get; private init; }

    /// <summary>The account that made the correction.</summary>
    public UserId Author { get; private init; }

    /// <summary>The capacity in which the caller made the correction.</summary>
    public string AuthorRole { get; private init; }

    /// <summary>When the change was made.</summary>
    public DateTimeOffset CorrectedAt { get; private init; }

    private AttendanceCorrection(AttendanceMark previousMark, AttendanceMark newMark, UserId author, DateTimeOffset correctedAt)
    {
        PreviousMark = previousMark;
        NewMark = newMark;
        Author = author;
        AuthorRole = "Trainer";
        CorrectedAt = correctedAt;
    }

    /// <summary>A trainer can only replace an existing mark with a different recorded mark.</summary>
    public static Result<AttendanceCorrection> Create(AttendanceMark previousMark, AttendanceMark newMark,
        UserId author, DateTimeOffset correctedAt)
    {
        ArgumentNullException.ThrowIfNull(previousMark);
        ArgumentNullException.ThrowIfNull(newMark);
        ArgumentNullException.ThrowIfNull(author);

        if (previousMark == newMark || previousMark == AttendanceMark.NotRecorded || newMark == AttendanceMark.NotRecorded)
        {
            return Result<AttendanceCorrection>.Failure(AttendanceSheetErrorCodes.InvalidCorrection,
                "A correction must replace a recorded mark with a different recorded mark.");
        }

        return Result<AttendanceCorrection>.Success(
            new AttendanceCorrection(previousMark, newMark, author, correctedAt.ToUniversalTime()));
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return PreviousMark;
        yield return NewMark;
        yield return Author;
        yield return AuthorRole;
        yield return CorrectedAt;
    }
}
