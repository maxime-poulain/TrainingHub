using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// What a training was called when a participant enrolled in one of its sessions, as their
/// enrollment keeps it (ADR 0185).
/// </summary>
/// <remarks>
/// <para>
/// The title is the Catalog's to give and to change. This is the copy one enrollment took of it,
/// once, when the seat was taken, so that its participant still recognizes what they enrolled in
/// after the training is renamed, changes hands, leaves the catalog or is deleted.
/// </para>
/// <para>
/// The bound is the one the Catalog holds a title to: the two contexts agree on it today, and a
/// title this context would refuse is kept as none rather than refusing the enrollment.
/// </para>
/// </remarks>
public sealed class AgreedTitle : ValueObject
{
    /// <summary>
    /// The longest a kept title may be.
    /// </summary>
    public const int MaximumLength = 100;

    /// <summary>
    /// The title, as the Catalog stated it.
    /// </summary>
    public string Value { get; private init; }

    private AgreedTitle(string value)
    {
        Value = value;
    }

    /// <summary>
    /// Builds an <see cref="AgreedTitle"/> from the title the Catalog states.
    /// </summary>
    /// <param name="value">The title as stated.</param>
    /// <returns>The value, or the rule it broke.</returns>
    public static Result<AgreedTitle> Create(string value)
    {
        var trimmed = value?.Trim();

        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaximumLength)
        {
            return Result<AgreedTitle>.Failure(EnrollmentErrorCodes.InvalidAgreedTitle,
                $"The title an enrollment keeps is between 1 and {MaximumLength} characters.");
        }

        return Result<AgreedTitle>.Success(new AgreedTitle(trimmed));
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        // Upper rather than lower, as the Catalog folds a title: a handful of characters lowercase
        // to the same letter without uppercasing to the same one.
        yield return Value.ToUpperInvariant();
    }

    /// <summary>
    /// Returns the value as text.
    /// </summary>
    public override string ToString() => Value;
}
