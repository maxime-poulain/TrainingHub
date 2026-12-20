using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>Minutes of instruction excluding breaks, as declared or corrected with a private reason.</summary>
public sealed class TeachingRecord : ValueObject
{
    /// <summary>The declaration includes any overrun. The refund calculation caps it at the scheduled duration.</summary>
    public int Minutes { get; }

    /// <summary>The account that supplied these minutes.</summary>
    public UserId AuthorId { get; }

    /// <summary>When the declaration or correction was made.</summary>
    public DateTimeOffset RecordedAt { get; }

    /// <summary>Only an administrative correction carries a reason.</summary>
    public AttendanceCorrectionReason? Reason { get; }

    /// <summary>Whether this record resolves a dispute.</summary>
    public bool IsAdministrative => Reason is not null;

    private TeachingRecord(int minutes, UserId authorId, DateTimeOffset recordedAt, AttendanceCorrectionReason? reason)
    {
        Minutes = minutes;
        AuthorId = authorId;
        RecordedAt = recordedAt;
        Reason = reason;
    }

    /// <summary>Preserve the actual minutes declared, independently of elapsed time.</summary>
    public static Result<TeachingRecord> Create(int minutes, UserId authorId, DateTimeOffset recordedAt,
        AttendanceCorrectionReason? reason = null)
    {
        ArgumentNullException.ThrowIfNull(authorId);
        return minutes < 0
            ? Result<TeachingRecord>.Failure(AttendanceSheetErrorCodes.InvalidTaughtMinutes,
                "Teaching minutes cannot be negative.")
            : Result<TeachingRecord>.Success(new TeachingRecord(minutes, authorId, recordedAt.ToUniversalTime(), reason));
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Minutes;
        yield return AuthorId;
        yield return RecordedAt;
        yield return Reason;
    }
}
