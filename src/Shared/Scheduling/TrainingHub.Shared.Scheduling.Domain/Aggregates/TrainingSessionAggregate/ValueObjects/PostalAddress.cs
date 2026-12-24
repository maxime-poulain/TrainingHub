using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// The postal address of a place where a session is delivered.
/// </summary>
/// <remarks>
/// Three parts and no country: every place of this product is in Belgium, which is also why a
/// schedule is written in the time of Brussels. The postal code is kept as written rather than
/// checked against a format, so that the day a place across a border is wanted the change is one
/// field added, not a rule removed.
/// </remarks>
public sealed class PostalAddress : ValueObject
{
    /// <summary>
    /// The longest a street line may be.
    /// </summary>
    public const int StreetMaximumLength = 200;

    /// <summary>
    /// The longest a postal code may be.
    /// </summary>
    public const int PostalCodeMaximumLength = 16;

    /// <summary>
    /// The longest the name of a city may be.
    /// </summary>
    public const int CityMaximumLength = 100;

    /// <summary>
    /// The street, with its number and whatever else the line carries.
    /// </summary>
    public string Street { get; private init; }

    /// <summary>
    /// The postal code, as written.
    /// </summary>
    public string PostalCode { get; private init; }

    /// <summary>
    /// The city.
    /// </summary>
    public string City { get; private init; }

    private PostalAddress(string street, string postalCode, string city)
    {
        Street = street;
        PostalCode = postalCode;
        City = city;
    }

    /// <summary>
    /// Builds a <see cref="PostalAddress"/> from raw input.
    /// </summary>
    /// <param name="street">The street line.</param>
    /// <param name="postalCode">The postal code.</param>
    /// <param name="city">The city.</param>
    /// <returns>The value, or every rule it broke.</returns>
    public static Result<PostalAddress> Create(string street, string postalCode, string city)
    {
        var errors = new ErrorCollection();

        var trimmedStreet = Required(
            street, StreetMaximumLength, $"The street of an address is between 1 and {StreetMaximumLength} characters.", errors);
        var trimmedPostalCode = Required(
            postalCode, PostalCodeMaximumLength, $"The postal code of an address is between 1 and {PostalCodeMaximumLength} characters.", errors);
        var trimmedCity = Required(
            city, CityMaximumLength, $"The city of an address is between 1 and {CityMaximumLength} characters.", errors);

        return errors.ToResult(new PostalAddress(trimmedStreet, trimmedPostalCode, trimmedCity));
    }

    private static string Required(string value, int maximumLength, ErrorSentence refusal, ErrorCollection errors)
    {
        var trimmed = value?.Trim() ?? string.Empty;

        if (trimmed.Length == 0 || trimmed.Length > maximumLength)
        {
            errors.Add(TrainingSessionErrorCodes.InvalidAddress, refusal);
        }

        return trimmed;
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Street.ToUpperInvariant();
        yield return PostalCode.ToUpperInvariant();
        yield return City.ToUpperInvariant();
    }
}
