using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// Why one occurrence was moved to another place, in the words of whoever confirmed it (ADR 0195).
/// </summary>
/// <remarks>
/// Always given, because the move departs from what participants enrolled for. Read by the session's
/// trainer and the administration, and told to nobody else.
/// </remarks>
public sealed class VenueChangeReason : ValueObject
{
    /// <summary>The longest reason kept.</summary>
    public const int MaximumLength = 500;

    /// <summary>The reason, trimmed.</summary>
    public string Value { get; private init; }

    private VenueChangeReason(string value)
    {
        Value = value;
    }

    /// <summary>
    /// Creates the reason for a change of venue.
    /// </summary>
    /// <param name="value">What was written.</param>
    /// <returns>The reason, or a refusal when it says nothing or too much.</returns>
    public static Result<VenueChangeReason> Create(string value)
    {
        var text = value?.Trim() ?? string.Empty;

        return text.Length is > 0 and <= MaximumLength
            ? Result<VenueChangeReason>.Success(new VenueChangeReason(text))
            : Result<VenueChangeReason>.Failure(TrainingSessionErrorCodes.InvalidVenueChangeReason,
                "Say why the class moves to another place, in at most 500 characters.");
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }
}
