using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate.ValueObjects;

/// <summary>
/// Why an administrator looks for the author of a comment, in their own words. The administration alone reads it.
/// </summary>
public sealed class SearchReason : ValueObject
{
    /// <summary>The longest reason kept.</summary>
    public const int MaximumLength = 500;

    /// <summary>The reason, trimmed.</summary>
    public string Value { get; private init; }

    private SearchReason(string value)
    {
        Value = value;
    }

    /// <summary>Creates the reason for a search.</summary>
    /// <param name="value">What was written.</param>
    /// <returns>The reason, or a refusal when it says nothing or too much.</returns>
    public static Result<SearchReason> Create(string value)
    {
        var text = value?.Trim() ?? string.Empty;

        return text.Length is > 0 and <= MaximumLength
            ? Result<SearchReason>.Success(new SearchReason(text))
            : Result<SearchReason>.Failure(AuthorSearchErrorCodes.InvalidReason,
                $"Say why you look for the author, in at most {MaximumLength} characters.");
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }
}
