using System.Globalization;
using System.Reflection;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Scheduling.Api.Extensions;
using TrainingHub.Shared.Scheduling.Api.Http;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>What leaves the product in a member's calendar file, and how a later file corrects it (ADR 0201).</summary>
public sealed class CalendarFileRules
{
    /// <summary>Each names a way in, or somebody.</summary>
    private static readonly string[] PrivateWords =
        ["Url", "Link", "Remote", "Access", "Instructions", "Address", "Street", "Postal", "Room", "Venue", "Name", "Email", "Note", "Trainer"];

    /// <summary>
    /// No exported commitment, carries a way in.
    /// </summary>
    /// <remarks>
    /// The writer turns whatever it receives into a file the member may synchronize or share, where no
    /// policy reaches it anymore. Adding the room's link to the contract breaks no build and no test
    /// otherwise.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0201",
        "the file gives no way in: no remote link, no address, no access instructions and no name or address of anybody")]
    public void NoExportedCommitment_CarriesAWayIn() =>
        new[] { typeof(PersonalCalendarExportDto), typeof(ExportedCommitmentDto) }
            .SelectMany(contract => contract
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(property => (Contract: contract, Property: property)))
            .Selected("property of an exported calendar")
            .SelectMany(entry => PrivateWords
                .Where(word => entry.Property.Name.Contains(word, StringComparison.Ordinal))
                .Select(word =>
                    $"{entry.Contract.Name}.{entry.Property.Name} carries '{word}'. A calendar file is copied and " +
                    "shared beyond the reach of the product, so it names the class, the role, the mode and the " +
                    "city, and My commitments gives the rest to whoever is signed in (ADR 0201)"))
            .ShouldHold();

    /// <summary>
    /// Every exported commitment, keeps its identifier under a higher sequence.
    /// </summary>
    /// <remarks>
    /// A calendar application matches on the identifier and keeps the highest sequence. Lose either and
    /// a second import adds the class again, or leaves its former slot standing.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0201",
        "each class keeps one identifier for each role, so importing a later file corrects an earlier one")]
    public void EveryExportedCommitment_KeepsItsIdentifierUnderAHigherSequence()
    {
        var takenAt = new DateTimeOffset(2027, 3, 1, 8, 0, 0, TimeSpan.Zero);
        var occurrence = Guid.CreateVersion7();
        var writer = new ServiceCollection().AddLogging().AddLocalization().AddCommitmentCalendarFile()
            .BuildServiceProvider().GetRequiredService<CommitmentCalendarFile>();

        typeof(ExportedCommitmentDto)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral)
            .Select(field => (string)field.GetRawConstantValue()!)
            .Selected("standing an exported commitment can have")
            .SelectMany(standing => new[] { "Participant", "Trainer" }.Select(role => (standing, role)))
            .Where(entry =>
            {
                var (identifier, sequence) = Event(ExportedCommitmentDto.Held, entry.role, takenAt);
                var (laterIdentifier, laterSequence) = Event(entry.standing, entry.role, takenAt.AddSeconds(1));
                return identifier != laterIdentifier || sequence >= laterSequence;
            })
            .Select(entry =>
                $"A commitment held as {entry.role} and later {entry.standing} is not one event whose sequence grew. " +
                "Importing the later file would add it again or leave its former slot standing (ADR 0201)")
            .ShouldHold();

        (string Identifier, int Sequence) Event(string standing, string role, DateTimeOffset at)
        {
            var lines = Encoding.UTF8.GetString(writer.Write(new PersonalCalendarExportDto(at,
                [new(occurrence, "Title", role, standing, null, null, null, false, at.AddDays(1), at.AddDays(2))]))).Split("\r\n");
            return (lines.Single(line => line.StartsWith("UID:", StringComparison.Ordinal)),
                int.Parse(lines.Single(line => line.StartsWith("SEQUENCE:", StringComparison.Ordinal))["SEQUENCE:".Length..],
                    CultureInfo.InvariantCulture));
        }
    }
}
