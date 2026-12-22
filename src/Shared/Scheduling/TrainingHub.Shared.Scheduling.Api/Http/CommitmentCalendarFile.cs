using System.Globalization;
using Microsoft.Extensions.Localization;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;
using TrainingHub.Translations;

namespace TrainingHub.Shared.Scheduling.Api.Http;

/// <summary>Writes a member's commitments as an iCalendar file they can import (ADR 0201).</summary>
/// <remarks>
/// One event per occurrence and role, under an identifier no move, postponement or replacement
/// changes. Importing a later file therefore updates the events of an earlier one (CAL-15). The file
/// declares no method and no organizer: nobody is invited, and an organizer would be an address.
/// </remarks>
/// <param name="words">The words of "My commitments", in the request's language.</param>
/// <param name="sessions">The names of the delivery modes.</param>
/// <param name="enrollments">What to call a training whose title is no longer known.</param>
public sealed class CommitmentCalendarFile(
    IStringLocalizer<CalendarResources> words,
    IStringLocalizer<SessionResources> sessions,
    IStringLocalizer<EnrollmentResources> enrollments)
{
    /// <summary>The media type of an iCalendar file.</summary>
    public const string ContentType = "text/calendar";

    /// <summary>The name the browser gives the file, in every language.</summary>
    public const string FileName = "my-commitments.ics";

    // Sequence numbers are 32-bit integers. Counting from here leaves room until 2088.
    private static readonly DateTimeOffset SequenceOrigin = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Writes every commitment of an export.</summary>
    /// <param name="export">What the member holds and what they no longer do. Holds one entry or more.</param>
    /// <returns>The file in UTF-8.</returns>
    public byte[] Write(PersonalCalendarExportDto export)
    {
        ArgumentNullException.ThrowIfNull(export);

        var text = new CalendarText()
            .Line("BEGIN", "VCALENDAR")
            .Line("VERSION", "2.0")
            .Line("PRODID", "-//TrainingHub//My commitments//EN");
        foreach (var commitment in export.Commitments)
        {
            WriteEvent(text, commitment, export.TakenAt);
        }

        return text.Line("END", "VCALENDAR").ToUtf8();
    }

    private void WriteEvent(CalendarText text, ExportedCommitmentDto commitment, DateTimeOffset takenAt)
    {
        var held = commitment.Standing == ExportedCommitmentDto.Held;
        text.Line("BEGIN", "VEVENT")
            .Line("UID", $"{commitment.TrainingOccurrenceId:D}-{(IsTeaching(commitment) ? "trainer" : "participant")}@traininghub")
            .Instant("DTSTAMP", takenAt)
            .Line("SEQUENCE", Sequence(takenAt))
            .Instant("DTSTART", commitment.StartsAt)
            .Instant("DTEND", commitment.EndsAt)
            .Text("SUMMARY", Summary(commitment))
            .Text("DESCRIPTION", Description(commitment));
        if (held && commitment.City is { } city)
        {
            text.Text("LOCATION", city);
        }

        // A former slot keeps nobody busy, and clients strike a canceled event out or remove it. A class
        // missed on break takes place and stays readable, and leaves the member's time free.
        text.Line("STATUS", held || commitment.Standing == ExportedCommitmentDto.OnBreak ? "CONFIRMED" : "CANCELLED")
            .Line("TRANSP", held ? "OPAQUE" : "TRANSPARENT")
            .Line("END", "VEVENT");
    }

    // The instant of the read is the one value that always grows and that nobody has to store. A client
    // ignores an event whose sequence is lower than the one it holds, so an old file undoes nothing.
    private static string Sequence(DateTimeOffset takenAt)
        => ((long)(takenAt - SequenceOrigin).TotalSeconds).ToString(CultureInfo.InvariantCulture);

    private string Summary(ExportedCommitmentDto commitment)
    {
        var title = commitment.TrainingTitle ?? enrollments["TrainingNoLongerOffered"].Value;
        return commitment.Standing switch
        {
            ExportedCommitmentDto.Held => title,
            ExportedCommitmentDto.OnBreak => words["FileOnBreak", title],
            ExportedCommitmentDto.AwaitingNewDate => words["FileAwaitingDate", title],
            ExportedCommitmentDto.Canceled => words["FileCanceled", title],
            _ => words["FileGivenUp", title]
        };
    }

    private string Description(ExportedCommitmentDto commitment)
    {
        var second = commitment.Standing switch
        {
            ExportedCommitmentDto.Held => Delivery(commitment),
            ExportedCommitmentDto.OnBreak => words["FileBreakSlot"].Value,
            _ => words["FileFormerSlot"].Value
        };
        string?[] lines = [Role(commitment), second, words["FileDetails"].Value];
        return string.Join('\n', lines.Where(line => line is not null));
    }

    private string Role(ExportedCommitmentDto commitment) => (IsTeaching(commitment), commitment.IsReplacement) switch
    {
        (true, true) => words["Covering"],
        (true, false) => words["Teaching"],
        (false, true) => words["AttendingWithReplacement"],
        _ => words["Attending"]
    };

    private string? Delivery(ExportedCommitmentDto commitment) => (commitment.Seat ?? commitment.Mode) switch
    {
        "Onsite" => sessions["ModeOnsite"].Value,
        "Remote" => sessions["ModeRemote"].Value,
        "Hybrid" => sessions["ModeHybrid"].Value,
        _ => null
    };

    private static bool IsTeaching(ExportedCommitmentDto commitment) => commitment.Role == "Trainer";
}
