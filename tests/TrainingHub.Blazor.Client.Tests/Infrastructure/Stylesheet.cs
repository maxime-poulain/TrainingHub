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
}
