using System.Globalization;
using System.Text.RegularExpressions;

namespace TrainingHub.Blazor.Client.Tests.Infrastructure;

/// <summary>The application's stylesheet, for what no rendered markup can show.</summary>
internal static class Stylesheet
{
    private static readonly string Rules = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "app.css"));

    /// <summary>Whether what a selector finds is outlined in brass under the keyboard's focus.</summary>
    /// <param name="selector">The selector, without its pseudo-class.</param>
    public static bool HasABrassFocus(string selector) => Regex.IsMatch(
        Rules,
        $@"{Regex.Escape($"{selector}:focus-visible")}\s*(,[^{{}}]*)?\{{\s*outline: 2px solid var\(--mud-palette-secondary\);",
        RegexOptions.None,
        TimeSpan.FromSeconds(5));

    /// <summary>Whether what does not fit on a row goes to the next line instead of being squeezed.</summary>
    /// <param name="selector">The whole selector of the rule.</param>
    public static bool Wraps(string selector) => Regex.IsMatch(
        Rules,
        $@"^{Regex.Escape(selector)}\s*\{{[^{{}}]*\bflex-wrap: wrap;",
        RegexOptions.Multiline,
        TimeSpan.FromSeconds(5));

    /// <summary>
    /// The percentage of brass a rule mixes over the surface to paint its background, or
    /// <see langword="null"/> when it does not.
    /// </summary>
    /// <param name="selector">The whole selector of the rule.</param>
    public static int? ShareOfBrass(string selector)
    {
        var rule = Regex.Match(
            Rules,
            $@"^{Regex.Escape(selector)}\s*\{{\s*background-color: color-mix\(in srgb, "
            + @"var\(--mud-palette-secondary\) (?<share>\d+)%, var\(--mud-palette-surface\)\);",
            RegexOptions.Multiline,
            TimeSpan.FromSeconds(5));

        return rule.Success ? int.Parse(rule.Groups["share"].Value, CultureInfo.InvariantCulture) : null;
    }
}
