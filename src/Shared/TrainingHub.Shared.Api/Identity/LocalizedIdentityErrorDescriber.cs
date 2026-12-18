using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using TrainingHub.Translations;

namespace TrainingHub.Shared.Api.Identity;

/// <summary>
/// Describes Identity's refusals in the caller's language, read from the account family.
/// </summary>
/// <remarks>
/// Overrides exactly the refusals the product can meet under its options: a taken or malformed
/// username or address, a password too short, a wrong password, and the two generic failures.
/// The composition refusals cannot happen, because ADR 0156 turned every composition rule off, and
/// the role refusals happen only to the development seeder, which logs them. The code stays
/// Identity's, so a client keyed on <c>DuplicateEmail</c> keeps working; only the sentence is
/// translated (ADR 0158). The localizer reads the culture the API resolved for the request.
/// </remarks>
public sealed class LocalizedIdentityErrorDescriber(IStringLocalizer<AccountResources> words)
    : IdentityErrorDescriber
{
    /// <inheritdoc />
    public override IdentityError DefaultError() => Describe(nameof(DefaultError));

    /// <inheritdoc />
    public override IdentityError ConcurrencyFailure() => Describe(nameof(ConcurrencyFailure));

    /// <inheritdoc />
    public override IdentityError PasswordMismatch() => Describe(nameof(PasswordMismatch));

    /// <inheritdoc />
    public override IdentityError InvalidUserName(string? userName) =>
        Describe(nameof(InvalidUserName), userName ?? string.Empty);

    /// <inheritdoc />
    public override IdentityError InvalidEmail(string? email) => Describe(nameof(InvalidEmail), email ?? string.Empty);

    /// <inheritdoc />
    public override IdentityError DuplicateUserName(string userName) =>
        Describe(nameof(DuplicateUserName), userName);

    /// <inheritdoc />
    public override IdentityError DuplicateEmail(string email) => Describe(nameof(DuplicateEmail), email);

    /// <inheritdoc />
    public override IdentityError PasswordTooShort(int length) => Describe(nameof(PasswordTooShort), length);

    private IdentityError Describe(string code, params object[] arguments) =>
        new() { Code = code, Description = words[code, arguments] };
}
