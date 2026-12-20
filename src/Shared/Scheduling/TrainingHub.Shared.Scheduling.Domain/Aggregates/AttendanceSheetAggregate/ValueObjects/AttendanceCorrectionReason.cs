using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>The private justification for an administrator's correction.</summary>
public sealed class AttendanceCorrectionReason : ValueObject
{
    /// <summary>Maximum length after trimming surrounding whitespace.</summary>
    public const int MaximumLength = 500;

    /// <summary>What the administrator wrote.</summary>
    public string Text { get; private init; }

    private AttendanceCorrectionReason(string text)
    {
        Text = text;
    }

    /// <summary>Validate the reason without echoing private text in a refusal.</summary>
    public static Result<AttendanceCorrectionReason> Create(string? text)
    {
        var trimmed = text?.Trim();
        return trimmed is null or { Length: 0 or > MaximumLength }
            ? Result<AttendanceCorrectionReason>.Failure(AttendanceSheetErrorCodes.InvalidCorrectionReason,
                $"Enter a reason of 1 to {MaximumLength} characters.")
            : Result<AttendanceCorrectionReason>.Success(new AttendanceCorrectionReason(trimmed));
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Text;
    }
}
