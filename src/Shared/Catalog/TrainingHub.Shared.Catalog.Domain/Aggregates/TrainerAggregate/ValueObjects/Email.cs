using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using EmailValidation;

namespace TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate.ValueObjects;

/// <summary>
/// An address a trainer is reachable at.
/// <para>
/// Validated on construction, so an <see cref="Email"/> that exists is well formed. The rule is
/// the domain's own and deliberately not .NET's <c>EmailAddress</c> attribute: the two disagree,
/// and an API refusing what the domain accepts would be worse than one asking later.
/// </para>
/// </summary>
public sealed class Email : ValueObject
{
    /// <summary>
    /// The longest address there is: a local part of 64 characters, a domain of 255, and the
    /// separator (RFC 5321). The column that stores an address is exactly this wide, so an address
    /// accepted here is never refused by the save (ADR 0153).
    /// </summary>
    public const int MaximumLength = 320;

    /// <summary>
    /// The address in full, local part and domain together.
    /// </summary>
    public string FullAddress { get; }

    /// <summary>
    /// The mailbox name, before the separator.
    /// </summary>
    public string LocalPart => FullAddress[..SeparatorIndex];

    /// <summary>
    /// The domain the mailbox belongs to, after the separator.
    /// </summary>
    public string Domain => FullAddress[(SeparatorIndex + 1)..];

    /// <summary>
    /// Position of the <c>@</c> separating the local part from the domain.
    /// </summary>
    /// <remarks>
    /// The <em>last</em> <c>@</c>, not the first. A domain never contains an unquoted one, but a
    /// quoted local part may: <c>"a@b"@example.com</c> is a single mailbox whose domain is
    /// <c>example.com</c>, where splitting on the first separator reported <c>b"</c>. Slicing also
    /// spares the intermediate array <c>Split</c> allocated on every read — the returned substring
    /// is now the only allocation.
    /// No guard for a missing separator: an <see cref="Email"/> only exists through
    /// <see cref="Create"/>, which rejects anything that is not a valid address.
    /// </remarks>
    private int SeparatorIndex => FullAddress.LastIndexOf('@', StringComparison.Ordinal);

    private Email(string fullAddress)
    {
        FullAddress = fullAddress;
    }

    /// <summary>
    /// Builds an <see cref="Email"/> from raw input.
    /// </summary>
    /// <returns>
    /// The value, or every rule it broke. Failure is returned rather than thrown: a
    /// caller sending three bad fields learns about all three at once.
    /// </returns>
    public static Result<Email> Create(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return Result<Email>.Failure(new Error(TrainerErrorCodes.InvalidEmail, "Email should not be empty."));
        }

        if (email.Length > MaximumLength)
        {
            return Result<Email>.Failure(new Error(TrainerErrorCodes.InvalidEmail,
                $"Email is longer than {MaximumLength} characters."));
        }

        if (!IsValidFormat(email))
        {
            return Result<Email>.Failure(new Error(TrainerErrorCodes.InvalidEmail, "Email format is invalid."));
        }

        return Result<Email>.Success(new Email(email));
    }

    private static bool IsValidFormat(string email) => EmailValidator.Validate(email);

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return FullAddress;
    }
}
