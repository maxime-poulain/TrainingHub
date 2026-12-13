using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// What a participant needs to know to get in: the floor and the door for a place, the access code
/// or the waiting room for a remote one.
/// </summary>
/// <remarks>
/// One type for both, because the rule is the same and so is the meaning: words that complete an
/// address, whichever kind of address it is. Optional wherever it appears, which is why blank is
/// a refusal here rather than empty instructions.
/// </remarks>
public sealed class AccessInstructions : ValueObject
{
    /// <summary>
    /// The longest instructions may be.
    /// </summary>
    public const int MaximumLength = 500;

    /// <summary>
    /// The text this value object wraps.
    /// </summary>
    public string Value { get; private init; }

    private AccessInstructions(string value)
    {
        Value = value;
    }

    /// <summary>
    /// Builds <see cref="AccessInstructions"/> from raw input.
    /// </summary>
    /// <param name="value">The instructions as written.</param>
    /// <returns>The value, or the rule it broke.</returns>
    public static Result<AccessInstructions> Create(string value)
    {
        var trimmed = value?.Trim();

        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaximumLength)
        {
            return Result<AccessInstructions>.Failure(TrainingSessionErrorCodes.InvalidInstructions,
                $"Access instructions are between 1 and {MaximumLength} characters.");
        }

        return Result<AccessInstructions>.Success(new AccessInstructions(trimmed));
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }

    /// <summary>
    /// Returns the value as text.
    /// </summary>
    public override string ToString() => Value;
}
