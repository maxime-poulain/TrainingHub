using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// What a trainer chose to write about canceling a session. Confidential: participants are told
/// the <see cref="CancellationCause"/>, never this.
/// </summary>
public sealed class CancellationNote : ValueObject
{
    /// <summary>
    /// The longest a note may be, once trimmed.
    /// </summary>
    public const int MaximumLength = 500;

    /// <summary>
    /// The text, trimmed.
    /// </summary>
    public string Value { get; private init; }

    private CancellationNote(string value)
    {
        Value = value;
    }

    /// <summary>
    /// Builds a note from what the trainer wrote.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The note, or a refusal when it is blank or longer than <see cref="MaximumLength"/>.</returns>
    public static Result<CancellationNote> Create(string value)
    {
        var text = value?.Trim() ?? string.Empty;

        return text.Length is > 0 and <= MaximumLength
            ? Result<CancellationNote>.Success(new CancellationNote(text))
            : Result<CancellationNote>.Failure(TrainingSessionErrorCodes.InvalidCancellationNote,
                $"A cancellation note says something, in at most {MaximumLength} characters.");
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }
}
