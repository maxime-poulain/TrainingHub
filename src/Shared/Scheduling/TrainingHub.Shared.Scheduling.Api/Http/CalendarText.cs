using System.Globalization;
using System.Text;

namespace TrainingHub.Shared.Scheduling.Api.Http;

/// <summary>
/// Writes the content lines of an iCalendar file: CRLF endings, escaped text, UTC instants and
/// lines folded at 75 octets (RFC 5545, sections 3.1 and 3.3).
/// </summary>
internal sealed class CalendarText
{
    private const int MaximumOctets = 75;
    private const string LineEnd = "\r\n";

    private readonly StringBuilder _content = new();

    /// <summary>Adds a property whose value needs no escaping, such as an identifier.</summary>
    public CalendarText Line(string name, string value)
    {
        var octets = 0;

        // Whole characters only. The limit counts octets, and half a Cyrillic letter is no letter.
        foreach (var rune in $"{name}:{value}".EnumerateRunes())
        {
            if (octets + rune.Utf8SequenceLength > MaximumOctets)
            {
                _content.Append(LineEnd).Append(' ');
                octets = 1;
            }

            _content.Append(rune);
            octets += rune.Utf8SequenceLength;
        }

        _content.Append(LineEnd);
        return this;
    }

    /// <summary>Adds a property a person wrote or reads.</summary>
    public CalendarText Text(string name, string value) => Line(name, Escape(value));

    /// <summary>Adds an instant in UTC, which no change to or from summer time can move.</summary>
    public CalendarText Instant(string name, DateTimeOffset value)
        => Line(name, value.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture));

    /// <summary>The file, in the encoding iCalendar assumes when none is declared.</summary>
    public byte[] ToUtf8() => Encoding.UTF8.GetBytes(_content.ToString());

    // A line break inside a title would start a property of its own, so it becomes the two characters
    // the format reads as one. Any other control character is not allowed in text at all.
    private static string Escape(string value)
    {
        var escaped = new StringBuilder(value.Length);
        foreach (var character in value.ReplaceLineEndings("\n"))
        {
            _ = character switch
            {
                '\n' => escaped.Append(@"\n"),
                '\\' or ';' or ',' => escaped.Append('\\').Append(character),
                '\t' => escaped.Append(character),
                _ when char.IsControl(character) => escaped,
                _ => escaped.Append(character)
            };
        }

        return escaped.ToString();
    }
}
