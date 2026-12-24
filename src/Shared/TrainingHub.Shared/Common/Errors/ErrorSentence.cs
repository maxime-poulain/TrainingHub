using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace TrainingHub.Shared.Common.Errors;

/// <summary>
/// The sentence that explains a refusal, with the values it carries kept apart from its words.
/// </summary>
/// <remarks>
/// The author of a refusal writes an ordinary string, interpolated or not, wherever this type is
/// expected. The compiler hands the literal parts and the values over separately, so
/// <c>$"A trainer cannot publish more than {MaximumPerTrainer} trainings."</c> becomes the template
/// <c>A trainer cannot publish more than {0} trainings.</c> and the value 10. The boundary finds the
/// translation of the template and puts the same value back into it (ADR 0218). This type knows no
/// language.
/// <para>
/// A string interpolated before it reaches this type is a finished text: its values can no longer be
/// told from its words. A helper that composes a sentence therefore answers this type, never a string.
/// </para>
/// </remarks>
[InterpolatedStringHandler]
public sealed class ErrorSentence
{
    private readonly StringBuilder _template;
    private readonly List<object?> _arguments;

    /// <summary>
    /// Starts a sentence. Called by the compiler for an interpolated string.
    /// </summary>
    /// <param name="literalLength">How many characters the words take.</param>
    /// <param name="formattedCount">How many values the sentence carries.</param>
    public ErrorSentence(int literalLength, int formattedCount)
    {
        _template = new StringBuilder(literalLength);
        _arguments = [with(formattedCount)];
    }

    /// <summary>
    /// The words, as a composite format whose placeholders stand for <see cref="Arguments"/>.
    /// </summary>
    public string Template => _template.ToString();

    /// <summary>
    /// The values, in the order the sentence was written with.
    /// </summary>
    public IReadOnlyList<object?> Arguments => _arguments.AsReadOnly();

    /// <summary>
    /// Adds words. Called by the compiler for an interpolated string.
    /// </summary>
    /// <param name="value">The words.</param>
    public void AppendLiteral(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        _template.Append(value.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal));
    }

    /// <summary>
    /// Adds a value. Called by the compiler for an interpolated string.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="format">How the author wrote it, or <see langword="null"/> for its own form.</param>
    public void AppendFormatted<T>(T value, string? format = null)
    {
        _template.Append('{').Append(_arguments.Count.ToString(CultureInfo.InvariantCulture));

        if (format is not null)
        {
            _template.Append(':').Append(format);
        }

        _template.Append('}');
        _arguments.Add(value);
    }

    /// <summary>
    /// Takes a sentence that carries no value.
    /// </summary>
    /// <param name="sentence">The words.</param>
    public static implicit operator ErrorSentence(string sentence) => FromString(sentence);

    /// <summary>
    /// Takes a sentence that carries no value.
    /// </summary>
    /// <param name="sentence">The words.</param>
    /// <returns>The sentence.</returns>
    public static ErrorSentence FromString(string sentence)
    {
        ArgumentNullException.ThrowIfNull(sentence);

        var fixedSentence = new ErrorSentence(sentence.Length, 0);
        fixedSentence.AppendLiteral(sentence);

        return fixedSentence;
    }

    /// <summary>
    /// The sentence as its author wrote it, in English and under no culture.
    /// </summary>
    public override string ToString() => string.Format(CultureInfo.InvariantCulture, Template, [.. _arguments]);
}
