using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// What a place is called by the people who go there: a building, a training center, a room.
/// </summary>
/// <remarks>
/// Optional on a <see cref="TrainingLocation"/>, which is why blank is a refusal here rather than
/// an empty name: a place without a name carries none at all.
/// </remarks>
public sealed class VenueName : ValueObject
{
    /// <summary>
    /// The longest a venue's name may be.
    /// </summary>
    public const int MaximumLength = 100;

    /// <summary>
    /// The text this value object wraps.
    /// </summary>
    public string Value { get; private init; }

    private VenueName(string value)
    {
        Value = value;
    }

    /// <summary>
    /// Builds a <see cref="VenueName"/> from raw input.
    /// </summary>
    /// <param name="value">The name as written.</param>
    /// <returns>The value, or the rule it broke.</returns>
    public static Result<VenueName> Create(string value)
    {
        var trimmed = value?.Trim();

        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaximumLength)
        {
            return Result<VenueName>.Failure(TrainingSessionErrorCodes.InvalidVenueName,
                $"The name of a venue is between 1 and {MaximumLength} characters.");
        }

        return Result<VenueName>.Success(new VenueName(trimmed));
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value.ToUpperInvariant();
    }

    /// <summary>
    /// Returns the value as text.
    /// </summary>
    public override string ToString() => Value;
}
