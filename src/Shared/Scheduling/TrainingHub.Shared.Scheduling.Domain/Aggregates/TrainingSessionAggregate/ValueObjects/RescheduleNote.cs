using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// What the person who moved an occurrence chose to write about it.
/// </summary>
/// <remarks>
/// Confidential: it may say why a trainer could not come, so it stays on the session and travels
/// on no event. Optional too, which is why blank is a refusal here rather than an empty note: a
/// reschedule without a note carries none at all.
/// </remarks>
public sealed class RescheduleNote : ValueObject
{
    /// <summary>
    /// The longest a note may be.
    /// </summary>
    public const int MaximumLength = 500;

    /// <summary>
    /// The text this value object wraps.
    /// </summary>
    public string Value { get; private init; }

    private RescheduleNote(string value)
    {
        Value = value;
    }

    /// <summary>
    /// Builds a <see cref="RescheduleNote"/> from raw input.
    /// </summary>
    /// <param name="value">What was written.</param>
    /// <returns>The value, or the rule it broke.</returns>
    public static Result<RescheduleNote> Create(string value)
    {
        var trimmed = value?.Trim();

        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaximumLength)
        {
            return Result<RescheduleNote>.Failure(TrainingSessionErrorCodes.InvalidRescheduleNote,
                $"A reschedule note is between 1 and {MaximumLength} characters.");
        }

        return Result<RescheduleNote>.Success(new RescheduleNote(trimmed));
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }
}
