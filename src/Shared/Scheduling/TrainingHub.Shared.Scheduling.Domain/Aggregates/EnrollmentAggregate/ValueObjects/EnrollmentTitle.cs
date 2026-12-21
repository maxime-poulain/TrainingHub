using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>The wording supplied by Catalog when a participant took a seat.</summary>
public sealed class EnrollmentTitle : ValueObject
{
    /// <summary>The largest title that fits on an enrollment.</summary>
    public const int MaximumLength = 100;

    /// <summary>The original spelling and capitalization.</summary>
    public string Value { get; }

    private EnrollmentTitle(string value) => Value = value;

    /// <summary>Preserves the title exactly as it was offered.</summary>
    public static Result<EnrollmentTitle> Create(string value) =>
        string.IsNullOrWhiteSpace(value) || value.Length > MaximumLength
            ? Result<EnrollmentTitle>.Failure(EnrollmentErrorCodes.InvalidTitle, "The training title is missing or too long.")
            : Result<EnrollmentTitle>.Success(new EnrollmentTitle(value));

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }
}
