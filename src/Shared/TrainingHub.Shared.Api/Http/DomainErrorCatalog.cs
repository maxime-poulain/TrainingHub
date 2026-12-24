using System.Collections;
using System.Globalization;
using System.Resources;
using Microsoft.Extensions.Localization;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Translations;

namespace TrainingHub.Shared.Api.Http;

/// <summary>
/// Finds the sentence of a refusal in the language of the request.
/// </summary>
/// <remarks>
/// The neutral entries of <see cref="DomainErrorResources"/> repeat the authored templates word for
/// word, so they say which entry a refusal means. One code may therefore own several entries, such as
/// <c>Training.Withheld.Publish</c> and <c>Training.Withheld.Delete</c>, and the values of the
/// sentence take the place the translation gives them (ADR 0218).
/// </remarks>
internal static class DomainErrorCatalog
{
    private static readonly Lazy<ILookup<string, string>> KeysByTemplate = new(ReadNeutralEntries);

    /// <summary>
    /// Says a refusal in the language of the request.
    /// </summary>
    /// <remarks>
    /// A sentence the catalog does not hold falls back on the entry of its code alone, which receives
    /// the authored sentence as its only value, then on the authored English.
    /// </remarks>
    /// <param name="error">The refusal.</param>
    /// <param name="localizer">The catalog, under the culture of the request.</param>
    /// <returns>The sentence to answer with.</returns>
    public static string Say(Error error, IStringLocalizer<DomainErrorResources> localizer)
    {
        var code = error.ErrorCode.Value;
        var key = KeysByTemplate.Value[error.Sentence.Template].FirstOrDefault(candidate => Belongs(candidate, code));

        if (key is not null)
        {
            return string.Format(CultureInfo.CurrentCulture, localizer[key].Value, [.. error.Sentence.Arguments]);
        }

        var shared = localizer[code, error.ErrorMessage];

        return shared.ResourceNotFound ? error.ErrorMessage : shared.Value;
    }

    /// <summary>Whether an entry is a code's own, or one of the sentences named after it.</summary>
    private static bool Belongs(string key, string code) =>
        key == code || key.StartsWith(code + ".", StringComparison.Ordinal);

    private static ILookup<string, string> ReadNeutralEntries() =>
        new ResourceManager(typeof(DomainErrorResources))
            .GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false)!
            .Cast<DictionaryEntry>()
            .ToLookup(entry => (string)entry.Value!, entry => (string)entry.Key, StringComparer.Ordinal);
}
