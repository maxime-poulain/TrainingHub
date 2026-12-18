using System.Globalization;
using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using TrainingHub.Shared.Api.Identity;
using TrainingHub.Translations;
using Xunit;

namespace TrainingHub.Shared.Api.Tests.Identity;

/// <summary>
/// Identity's refusals, described in the caller's language from the account family, under the
/// codes Identity itself gives them (ADR 0158).
/// </summary>
/// <remarks>
/// Every override, in the neutral language and in French, against the real satellite assemblies:
/// a key missing from either file would answer the key itself, which these facts would read.
/// </remarks>
public sealed class LocalizedIdentityErrorDescriberTests
{
    /// <summary>
    /// Every refusal the product can meet, keeps Identity's code and answers the sentence of the
    /// caller's language.
    /// </summary>
    /// <param name="language">The culture the request resolved.</param>
    /// <param name="tooShort">The sentence a password of twelve characters too few answers.</param>
    /// <param name="duplicateEmail">The sentence a taken address answers.</param>
    [Theory]
    [InlineData("en", "A password must be at least 12 characters long.", "The email address 'ada@example.com' is already taken.")]
    [InlineData("fr", "Un mot de passe doit compter au moins 12 caractères.", "L'adresse e-mail « ada@example.com » est déjà utilisée.")]
    public void EveryRefusal_KeepsIdentitysCode_AndSpeaksTheCallersLanguage(
        string language, string tooShort, string duplicateEmail)
    {
        var refusals = InCulture(language, describer =>
        [
            describer.DefaultError(),
            describer.ConcurrencyFailure(),
            describer.PasswordMismatch(),
            describer.InvalidUserName("ada lovelace"),
            describer.InvalidEmail("ada"),
            describer.DuplicateUserName("ada"),
            describer.DuplicateEmail("ada@example.com"),
            describer.PasswordTooShort(12),
        ]);

        refusals.Select(refusal => refusal.Code).Should().Equal(
            nameof(IdentityErrorDescriber.DefaultError),
            nameof(IdentityErrorDescriber.ConcurrencyFailure),
            nameof(IdentityErrorDescriber.PasswordMismatch),
            nameof(IdentityErrorDescriber.InvalidUserName),
            nameof(IdentityErrorDescriber.InvalidEmail),
            nameof(IdentityErrorDescriber.DuplicateUserName),
            nameof(IdentityErrorDescriber.DuplicateEmail),
            nameof(IdentityErrorDescriber.PasswordTooShort));
        refusals.Should().AllSatisfy(refusal => refusal.Description.Should().NotBe(
            refusal.Code, "a key the family lacks would answer the key itself"));
        refusals[^1].Description.Should().Be(tooShort);
        refusals[^2].Description.Should().Be(duplicateEmail);
    }

    /// <summary>
    /// A username or an address Identity could not read, is named as nothing rather than failing.
    /// </summary>
    [Fact]
    public void AnAbsentNameOrAddress_IsDescribedAsEmpty()
    {
        var refusals = InCulture("en", describer =>
        [
            describer.InvalidUserName(null),
            describer.InvalidEmail(null),
        ]);

        refusals[0].Description.Should().StartWith("The username '' is invalid");
        refusals[1].Description.Should().Be("The email address '' is invalid.");
    }

    private static IdentityError[] InCulture(
        string language, Func<LocalizedIdentityErrorDescriber, IdentityError[]> describe)
    {
        using var provider = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider();
        var describer = new LocalizedIdentityErrorDescriber(
            provider.GetRequiredService<IStringLocalizer<AccountResources>>());

        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);

        try
        {
            return describe(describer);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
