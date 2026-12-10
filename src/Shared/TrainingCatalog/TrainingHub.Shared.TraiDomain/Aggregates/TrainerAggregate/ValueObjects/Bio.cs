using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainerAggregate.ValueObjects;

/// <summary>
/// The free-text presentation a trainer writes about themselves.
/// </summary>
/// <remarks>
/// How this is stored is none of the domain's business: <c>TrainerConfiguration</c> maps it as an
/// owned type, in the infrastructure. This class used to carry EF Core's <c>[Owned]</c> attribute
/// as well — redundant with that mapping, and the single reason the domain project referenced a
/// persistence package at all.
/// </remarks>
public sealed class Bio : ValueObject
{
    // private init, like every other value object here. A public init is a public setter as far as
    // reflection is concerned: it is an ordinary set accessor wearing a required modifier, and
    // anything holding a Bio could have built a different one with `with`-style initialization.
    // Create still reaches it — private means private to the type, and the object initializer below
    // is inside the type.

    /// <summary>
    /// The text this value object wraps.
    /// </summary>
    public string Value { get; private init; } = null!;

    private Bio()
    {
    }

    /// <summary>
    /// Builds a <see cref="Bio"/> from raw input.
    /// </summary>
    /// <remarks>
    /// Trimmed before it is measured, which is what makes the blank check mean what it says: a bio
    /// of five spaces was already refused, and is now refused for the reason given rather than by
    /// <c>IsNullOrWhiteSpace</c> reaching the same answer down a different path. The five hundred
    /// characters are counted on what is stored (ADR 0044).
    /// </remarks>
    /// <returns>
    /// The value, or every rule it broke. Failure is returned rather than thrown: a
    /// caller sending three bad fields learns about all three at once.
    /// </returns>
    public static Result<Bio> Create(string value)
    {
        var trimmed = value?.Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            return Result<Bio>.Failure(TrainerErrorCodes.BioEmpty, "Bio cannot be empty.");
        }

        if (trimmed.Length > 500)
        {
            return Result<Bio>.Failure(TrainerErrorCodes.BioExceeds500Characters, "Bio cannot exceed 500 characters.");
        }

        return Result<Bio>.Success(new Bio() { Value = trimmed });
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }
}
