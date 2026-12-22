using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.ValueObjects;

/// <summary>
/// Why rooms are closed, in the words of the administration, which alone reads it.
/// </summary>
public sealed class ClosureReason : ValueObject
{
    /// <summary>The longest reason kept.</summary>
    public const int MaximumLength = 500;

    /// <summary>The reason, trimmed.</summary>
    public string Value { get; private init; }

    private ClosureReason(string value)
    {
        Value = value;
    }

    /// <summary>Creates the reason for a closure.</summary>
    /// <param name="value">What was written.</param>
    /// <returns>The reason, or a refusal when it says nothing or too much.</returns>
    public static Result<ClosureReason> Create(string value)
    {
        var text = value?.Trim() ?? string.Empty;

        return text.Length is > 0 and <= MaximumLength
            ? Result<ClosureReason>.Success(new ClosureReason(text))
            : Result<ClosureReason>.Failure(RoomClosureErrorCodes.InvalidReason,
                "Say why the rooms are closed, in at most 500 characters.");
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }
}
