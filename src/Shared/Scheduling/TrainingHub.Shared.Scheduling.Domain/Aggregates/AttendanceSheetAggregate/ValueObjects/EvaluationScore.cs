using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>One integer grade out of ten. A missing grade is never zero.</summary>
public sealed class EvaluationScore : ValueObject
{
    /// <summary>The grade awarded by the trainer.</summary>
    public int Value { get; }

    /// <summary>Whether this grade contributes a negative result.</summary>
    public bool IsNegative => Value < 3;

    /// <summary>Whether the trainer must explain this grade.</summary>
    public bool RequiresComment => Value < 6;

    private EvaluationScore(int value) => Value = value;

    /// <summary>Accepts the inclusive scale from zero to ten.</summary>
    public static Result<EvaluationScore> Create(int value) => value is >= 0 and <= 10
        ? Result<EvaluationScore>.Success(new EvaluationScore(value))
        : Result<EvaluationScore>.Failure(AttendanceSheetErrorCodes.InvalidScore, "Enter a whole number from 0 to 10.");

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }
}
