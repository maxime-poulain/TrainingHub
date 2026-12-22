using System.Globalization;
using System.Text;
using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Scheduling.Api.Extensions;
using TrainingHub.Shared.Scheduling.Api.Http;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Api.Tests.Http;

/// <summary>
/// The calendar file as a calendar application reads it: RFC 5545's syntax, and the identifiers and
/// sequence that make a second import an update (ADR 0201).
/// </summary>
public sealed class CommitmentCalendarFileTests
{
    private static readonly Guid Occurrence = Guid.Parse("0197a1b2-0000-7000-8000-000000000001");
    private static readonly DateTimeOffset TakenAt = new(2027, 3, 1, 8, 0, 0, TimeSpan.Zero);

    /// <summary>A held class is one confirmed appointment, and the whole file reads as expected.</summary>
    [Fact]
    public void AHeldClass_IsAConfirmedAppointment()
    {
        var file = Read(Class());

        file.Should().Be(string.Join("\r\n",
            "BEGIN:VCALENDAR",
            "VERSION:2.0",
            "PRODID:-//TrainingHub//My commitments//EN",
            "BEGIN:VEVENT",
            "UID:0197a1b2-0000-7000-8000-000000000001-participant@traininghub",
            "DTSTAMP:20270301T080000Z",
            "SEQUENCE:226051200",
            "DTSTART:20270315T080000Z",
            "DTEND:20270315T110000Z",
            "SUMMARY:Watercolor",
            @"DESCRIPTION:Attending\nOn site\nOpen My commitments on TrainingHub for the ",
            " details.",
            "LOCATION:Namur",
            "STATUS:CONFIRMED",
            "TRANSP:OPAQUE",
            "END:VEVENT",
            "END:VCALENDAR",
            ""));
    }

    /// <summary>
    /// A later file updates the event of an earlier one: the same identifier, a higher sequence and
    /// the new slot. Two reads of the same second say the same thing.
    /// </summary>
    [Fact]
    public void AMovedClass_KeepsItsIdentifier_UnderAHigherSequence()
    {
        var moved = Class() with { StartsAt = TakenAt.AddDays(20), EndsAt = TakenAt.AddDays(20).AddHours(3) };

        var first = Lines(Read(Class()));
        var second = Lines(Read(moved, takenAt: TakenAt.AddSeconds(1)));

        Value(second, "UID").Should().Be(Value(first, "UID"));
        Sequence(second).Should().Be(Sequence(first) + 1);
        Value(second, "DTSTART").Should().NotBe(Value(first, "DTSTART"));
        Read(Class()).Should().Be(Read(Class()));
    }

    /// <summary>Attending and teaching the same occurrence are two events.</summary>
    [Fact]
    public void EachRole_HasItsOwnIdentifier()
    {
        var file = Lines(Read([Class(), Class() with { Role = "Trainer", Seat = null }]));

        file.Where(line => line.StartsWith("UID:", StringComparison.Ordinal)).Should().Equal(
            $"UID:{Occurrence}-participant@traininghub", $"UID:{Occurrence}-trainer@traininghub");
    }

    /// <summary>Whatever ended the appointment, its former slot blocks nobody's time and says why.</summary>
    [Theory]
    [InlineData(ExportedCommitmentDto.Canceled, "Canceled: Watercolor")]
    [InlineData(ExportedCommitmentDto.AwaitingNewDate, "New date pending: Watercolor")]
    [InlineData(ExportedCommitmentDto.GivenUp, "No longer in your commitments: Watercolor")]
    public void AFormerSlot_IsNoAppointment(string standing, string summary)
    {
        var file = Lines(Read(Class() with { Standing = standing }));

        file.Should().Contain("STATUS:CANCELLED").And.Contain("TRANSP:TRANSPARENT").And.NotContain("TRANSP:OPAQUE");
        Value(file, "SUMMARY").Should().Be(summary);
        Value(file, "DESCRIPTION").Should().Contain("no longer an appointment").And.NotContain("On site");
        file.Should().NotContain(line => line.StartsWith("LOCATION", StringComparison.Ordinal));
        Value(file, "UID").Should().Be($"{Occurrence}-participant@traininghub");
    }

    /// <summary>
    /// A class missed on break takes place without the participant: it stays readable, says so in their
    /// language and leaves their time free (ENR-70, CAL-19).
    /// </summary>
    [Theory]
    [InlineData("en", "On break: Watercolor", "Your seat is kept.")]
    [InlineData("fr", "En pause : Watercolor", "Votre place est conservée.")]
    [InlineData("ru", "Перерыв в обучении: Watercolor", "Место остаётся за вами.")]
    public void AClassOnBreak_StaysReadable_AndKeepsNobodyBusy(string culture, string summary, string kept)
    {
        var file = Lines(Read(Class() with { Standing = ExportedCommitmentDto.OnBreak }, culture: culture));

        file.Should().Contain("STATUS:CONFIRMED").And.Contain("TRANSP:TRANSPARENT").And.NotContain("TRANSP:OPAQUE");
        Value(file, "SUMMARY").Should().Be(summary);
        Value(file, "DESCRIPTION").Should().Contain(kept);
        file.Should().NotContain(line => line.StartsWith("LOCATION", StringComparison.Ordinal));
        Value(file, "UID").Should().Be($"{Occurrence}-participant@traininghub");
    }

    /// <summary>
    /// Nine in the morning in Brussels is eight o'clock UTC before the clocks change and seven after.
    /// An instant in UTC leaves the calendar no zone to guess.
    /// </summary>
    [Theory]
    [InlineData("2027-03-27T09:00:00+01:00", "20270327T080000Z")]
    [InlineData("2027-03-29T09:00:00+02:00", "20270329T070000Z")]
    public void EveryInstant_IsWrittenInUtc(string start, string expected)
    {
        var startsAt = DateTimeOffset.Parse(start, CultureInfo.InvariantCulture);

        Value(Lines(Read(Class() with { StartsAt = startsAt, EndsAt = startsAt.AddHours(1) })), "DTSTART").Should().Be(expected);
    }

    /// <summary>A title is text, whatever it holds. It can neither end its line nor start a property.</summary>
    [Fact]
    public void ATitle_CannotLeaveItsProperty()
    {
        var file = Lines(Read(Class() with { TrainingTitle = "Ink; paper, C:\\brass\r\nATTENDEE:mailto:x\u0007" }));

        Value(file, "SUMMARY").Should().Be(@"Ink\; paper\, C:\\brass\nATTENDEE:mailto:x");
        file.Should().NotContain(line => line.StartsWith("ATTENDEE", StringComparison.Ordinal));
    }

    /// <summary>No line passes 75 octets, no character is cut, and unfolding gives the title back.</summary>
    [Theory]
    [InlineData("Акварель для начинающих: бумага, пигмент и вода на каждый день недели и на выходные")]
    [InlineData("a🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨🎨")]
    public void ALongTitle_IsFoldedBetweenCharacters(string title)
    {
        var file = Read(Class() with { TrainingTitle = title });

        file.Split("\r\n").Should().OnlyContain(line => Encoding.UTF8.GetByteCount(line) <= 75);
        file.Should().NotContain("\uFFFD");
        file.Replace("\r\n", string.Empty, StringComparison.Ordinal).Should().NotContain("\n");
        Value(Lines(file), "SUMMARY").Should().Be(title.Replace(",", @"\,", StringComparison.Ordinal));
    }

    /// <summary>The words are the member's, and what a machine reads never changes with them.</summary>
    [Theory]
    [InlineData("en", "Canceled: Watercolor", "Teaching as a replacement")]
    [InlineData("fr", "Annulé : Watercolor", "Enseignement en remplacement")]
    [InlineData("ru", "Отменено: Watercolor", "Преподавание на замене")]
    public void TheWords_FollowTheLanguageOfTheRequest(string culture, string summary, string role)
    {
        var file = Lines(Read(Class() with
        {
            Role = "Trainer",
            Seat = null,
            IsReplacement = true,
            Standing = ExportedCommitmentDto.Canceled
        }, culture: culture));

        Value(file, "SUMMARY").Should().Be(summary);
        Value(file, "DESCRIPTION").Should().StartWith(role + @"\n");
        file.Should().Contain("STATUS:CANCELLED").And.Contain("DTSTART:20270315T080000Z");
    }

    /// <summary>A class followed remotely says so, without a link or a place.</summary>
    [Theory]
    [InlineData("Remote", null, "Attending a class taught by a replacement", "Remote")]
    [InlineData(null, "Hybrid", "Teaching", "Hybrid")]
    [InlineData(null, null, "Teaching", "Open My commitments")]
    public void TheDescription_SaysTheRoleAndTheMode(string? seat, string? mode, string role, string next)
    {
        var file = Lines(Read(Class() with
        {
            Role = seat is null ? "Trainer" : "Participant",
            IsReplacement = seat is not null,
            Seat = seat,
            Mode = mode,
            City = null,
            TrainingTitle = null
        }));

        Value(file, "DESCRIPTION").Should().StartWith($@"{role}\n{next}");
        Value(file, "SUMMARY").Should().Be("A training no longer offered");
        file.Should().NotContain(line => line.StartsWith("LOCATION", StringComparison.Ordinal));
    }

    /// <summary>Nobody is invited and nobody is named, so the file carries no address and no method.</summary>
    [Fact]
    public void TheFile_NamesNobody() =>
        Lines(Read(Class())).Select(line => line.Split(':')[0]).Should()
            .NotContain(["METHOD", "ORGANIZER", "ATTENDEE", "URL", "CONTACT", "COMMENT", "ATTACH"]);

    /// <summary>Both hosts answer the same file, or nothing when there is nothing to write.</summary>
    [Fact]
    public void TheAnswer_IsAFileToDownload_OrNoContent()
    {
        var controller = new Controller();
        var writer = Services().GetRequiredService<CommitmentCalendarFile>();

        var file = controller.CommitmentsFile(new PersonalCalendarExportDto(TakenAt, [Class()]), writer).Should().BeOfType<FileContentResult>().Subject;
        file.ContentType.Should().Be("text/calendar; charset=utf-8");
        file.FileDownloadName.Should().Be("my-commitments.ics");
        file.FileContents.Should().StartWith("BEGIN:VCALENDAR"u8.ToArray());
        controller.CommitmentsFile(new PersonalCalendarExportDto(TakenAt, []), writer).Should().BeOfType<NoContentResult>();
    }

    private static ExportedCommitmentDto Class() => new(Occurrence, "Watercolor", "Participant", ExportedCommitmentDto.Held,
        "Onsite", "Hybrid", "Namur", false, new DateTimeOffset(2027, 3, 15, 8, 0, 0, TimeSpan.Zero),
        new DateTimeOffset(2027, 3, 15, 11, 0, 0, TimeSpan.Zero));

    private static string Read(ExportedCommitmentDto commitment, DateTimeOffset? takenAt = null, string culture = "en")
        => Read([commitment], takenAt, culture);

    private static string Read(ExportedCommitmentDto[] commitments, DateTimeOffset? takenAt = null, string culture = "en")
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            var file = Services().GetRequiredService<CommitmentCalendarFile>();
            return Encoding.UTF8.GetString(file.Write(new PersonalCalendarExportDto(takenAt ?? TakenAt, commitments)));
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    private static ServiceProvider Services() => new ServiceCollection().AddLogging().AddLocalization().AddCommitmentCalendarFile().BuildServiceProvider();

    private static string[] Lines(string file) => file.Replace("\r\n ", string.Empty, StringComparison.Ordinal).Split("\r\n");

    private static string Value(string[] lines, string name)
        => lines.Single(line => line.StartsWith(name + ":", StringComparison.Ordinal))[(name.Length + 1)..];

    private static int Sequence(string[] lines) => int.Parse(Value(lines, "SEQUENCE"), CultureInfo.InvariantCulture);

    private sealed class Controller : ControllerBase;
}
