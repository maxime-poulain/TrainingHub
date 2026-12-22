using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>How long a class was actually taught, in whole minutes and without its breaks.</summary>
public sealed class TaughtMinutes : ValueObject
{
    /// <summary>The number of minutes, zero when nothing was taught.</summary>
    public int Value { get; }

    private TaughtMinutes(int value) => Value = value;

    /// <summary>Accepts zero and every positive number of minutes.</summary>
    public static Result<TaughtMinutes> Create(int value) => value >= 0
        ? Result<TaughtMinutes>.Success(new TaughtMinutes(value))
        : Result<TaughtMinutes>.Failure(AttendanceSheetErrorCodes.InvalidTaughtMinutes, "Teaching minutes cannot be negative.");

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }
}
