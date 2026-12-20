using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>Private words about a participant for one occurrence, independent of any assessment.</summary>
public sealed class AttendanceObservation : ValueObject
{
    /// <summary>Maximum length after trimming surrounding whitespace.</summary>
    public const int MaximumLength = 500;

    /// <summary>What the trainer observed.</summary>
    public string Text { get; private init; }

    /// <summary>When the trainer wrote the observation.</summary>
    public DateTimeOffset RecordedAt { get; private init; }

    private AttendanceObservation(string text, DateTimeOffset recordedAt)
    {
        Text = text;
        RecordedAt = recordedAt;
    }

    /// <summary>Require a nonempty observation without echoing private text in a refusal.</summary>
    public static Result<AttendanceObservation> Create(string text, DateTimeOffset recordedAt)
    {
        ArgumentNullException.ThrowIfNull(text);
        var trimmed = text.Trim();
        return trimmed.Length is 0 or > MaximumLength
            ? Result<AttendanceObservation>.Failure(AttendanceSheetErrorCodes.InvalidObservation,
                $"Enter an observation of 1 to {MaximumLength} characters.")
            : Result<AttendanceObservation>.Success(new AttendanceObservation(trimmed, recordedAt.ToUniversalTime()));
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Text;
        yield return RecordedAt;
    }
}
