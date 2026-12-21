using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Retention;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What expiry does to the lists, to the stored model and to the nightly review (ADR 0170), and when
/// an enrollment is unlinked from its participant (ADR 0184).
/// </summary>
/// <remarks>
/// The deadlines themselves are checked by <see cref="AttendanceRules.RetentionSeparatesGradesFromCorrections"/>.
/// These rules hold the decisions around them, each of which a plausible change would undo without
/// failing a single functional test: a new enrollment list paged from the bare table, a column that
/// keeps an average "for reporting", or a host whose settings switch the irreversible cleanup on.
/// </remarks>
public sealed partial class ParticipantRetentionRules
{
    private static readonly string[] RetentionDoors = [".VisibleEnrollments(", ".ForDiscipline("];

    /// <summary>
    /// Every enrollment page, is filtered by retention before it is counted.
    /// </summary>
    /// <remarks>
    /// <c>ToPagedResultAsync</c> counts the query it is given before it takes the page, so a filter
    /// applied afterwards, to the items, leaves the total and the page boundaries counting
    /// enrollments nobody may see. A page of enrollments is recognized by the total order every
    /// list of them is paged over, <c>NewestFirst&lt;Enrollment, …&gt;</c>, and its query must start
    /// from <c>VisibleEnrollments</c> or from <c>ForDiscipline</c>, which starts from it in turn,
    /// with no read of the bare <c>Enrollments</c> set in the same statement. Read from source,
    /// whole-line comments removed, because the order of the calls in a chain compiles away.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0170", "Filter enrollment pages before counting at 24 months from the end of the enrollment.")]
    public void EveryEnrollmentPage_IsFilteredBeforeItIsCounted()
    {
        var sources = SourceTree.SourceFiles
            .Where(file => SourceTree.Relative(file).StartsWith("src/", StringComparison.Ordinal)
                           && SourceTree.Relative(file).Contains("Scheduling.Infrastructure/", StringComparison.Ordinal)
                           && !SourceTree.IsGenerated(file))
            .Selected("source file of a Scheduling infrastructure project");

        var pages = sources
            .SelectMany(file => Code(file).Split(';')
                .Where(statement => statement.Contains("ToPagedResultAsync(", StringComparison.Ordinal)
                                    && statement.Contains("NewestFirst<Enrollment,", StringComparison.Ordinal))
                .Select(statement => (File: file, Statement: statement)))
            .Selected("statement that pages enrollments");

        var unfiltered = pages
            .Where(page => TheBareTable().IsMatch(page.Statement)
                           || !RetentionDoors.Any(door =>
                               page.Statement.Contains(door, StringComparison.Ordinal)
                               && page.Statement.IndexOf(door, StringComparison.Ordinal)
                                  < page.Statement.IndexOf("ToPagedResultAsync(", StringComparison.Ordinal)))
            .Select(page =>
                $"'{SourceTree.Relative(page.File)}' pages enrollments from a query that does not start at " +
                "VisibleEnrollments or ForDiscipline, or that also reads the bare Enrollments set. Its total and its pages would count enrollments whose " +
                "24-month window has closed (ADR 0170)");

        var discipline = sources
            .Where(file => Code(file).Contains("IQueryable<Enrollment> ForDiscipline(", StringComparison.Ordinal))
            .Selected("declaration of ForDiscipline")
            .Where(file => !Code(file).Contains(".VisibleEnrollments(", StringComparison.Ordinal)
                           || TheBareTable().IsMatch(Code(file)))
            .Select(file =>
                $"'{SourceTree.Relative(file)}' declares ForDiscipline without starting from VisibleEnrollments. " +
                "A disciplinary page would count expired enrollments (ADR 0170)");

        unfiltered.Concat(discipline).ShouldHold();
    }

    /// <summary>
    /// No stored shape of Scheduling, keeps an average, a mean or a sum of grades.
    /// </summary>
    /// <remarks>
    /// The mean of a participant is computed when it is read, from the grades that are still
    /// unexpired, so a grade that expires leaves it the moment it does. A stored average, a mean or
    /// a sum and a count kept to rebuild one would carry expired grades past their deadline, even
    /// anonymously. Read from both places a value can be stored: the columns of the model, nested
    /// complex properties included, and the private <c>Stored*</c> shapes the JSON documents are
    /// written from.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0170", "Recompute the mean from surviving grades without an archive.")]
    public void NoStoredShape_KeepsAnAverage()
    {
        using var context = new SchedulingDbContext(new DbContextOptionsBuilder<SchedulingDbContext>()
            .UseSqlServer("Server=model-only;Database=model-only")
            .Options);

        var columns = context.Model.GetEntityTypes()
            .Selected("entity of the Scheduling model")
            .SelectMany(entity => Members(entity.ClrType.Name, entity));

        var documents = Solution.SchedulingInfrastructure.DeclaredTypes()
            .Where(type => type.Name.StartsWith("Stored", StringComparison.Ordinal))
            .Selected("stored document shape of Scheduling")
            .SelectMany(type => type
                .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Select(property => $"{type.Name}.{property.Name}"));

        columns.Concat(documents)
            .Where(member => AnAggregateOfGrades().IsMatch(member[(member.LastIndexOf('.', StringComparison.Ordinal) + 1)..]))
            .Select(member =>
                $"{member} stores an aggregate of grades. The mean is recomputed from the grades that " +
                "survive, and nothing keeps an average, a mean or a sum that would outlive them (ADR 0170)")
            .ShouldHold();
    }

    /// <summary>
    /// The nightly review, only reports until a deployment turns cleanup on.
    /// </summary>
    /// <remarks>
    /// Turning <c>ReportOnly</c> off removes sheet details and unlinks enrollments for good, so the
    /// deployment owner does it only after reviewing the overdue counts, the backups and the holds
    /// (ADR 0184). The default therefore reports, and no settings file in the repository switches it
    /// off on a host's behalf.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0170", "Review sheets nightly. Report counts by default.")]
    public void TheNightlyReview_OnlyReportsUntilCleanupIsTurnedOn()
    {
        var defaults = new ParticipantRetentionOptions();
        var defaultViolations = defaults.ReportOnly
            ? []
            : new[]
            {
                $"{nameof(ParticipantRetentionOptions)}.{nameof(ParticipantRetentionOptions.ReportOnly)} defaults to " +
                "false. A host that sets nothing would start removing participant data (ADR 0170)",
            };

        SourceTree.AllFiles
            .Where(file => SourceTree.Relative(file).StartsWith("src/", StringComparison.Ordinal)
                           && Path.GetFileName(file).StartsWith("appsettings", StringComparison.Ordinal)
                           && file.EndsWith(".json", StringComparison.Ordinal))
            .Selected("host settings file")
            .Where(file => CleanupTurnedOn().IsMatch(SourceTree.ReadText(file)))
            .Select(file =>
                $"'{SourceTree.Relative(file)}' sets ParticipantRetention:ReportOnly to false. Only the " +
                "deployment owner turns cleanup on, after reviewing the overdue counts, the backups and the holds (ADR 0170, ADR 0184)")
            .Concat(defaultViolations)
            .ShouldHold();
    }

    /// <summary>
    /// An enrollment's participant is unlinked 31 days after the window that hides the enrollment closes.
    /// </summary>
    /// <remarks>
    /// Two deadlines follow each other: RET-01 hides the enrollment at 24 calendar months, and RET-04
    /// unlinks its participant 31 days later. Each is checked a tick before and at its instant, for an
    /// ordinary end and for a leap-day end, whose 24 months close on February 28. The domain behavior
    /// the nightly review calls is checked at the same instants, because a deadline the helper keeps
    /// and the behavior ignores protects nothing.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0184",
        "Unlink an enrollment from its participant 31 days after its 24-month operational window closes, and keep hiding it at 24 months.")]
    public async Task UnlinkingWaits31DaysAfterTheWindowCloses()
    {
        var boundaries = new List<(string Boundary, bool Holds)>();
        foreach (var (name, end) in new[]
                 {
                     ("an enrollment", new DateTimeOffset(2027, 3, 1, 0, 0, 0, TimeSpan.Zero)),
                     ("an enrollment that ended on a leap day", new DateTimeOffset(2028, 2, 29, 10, 0, 0, TimeSpan.Zero)),
                 })
        {
            var closes = end.AddMonths(ParticipantRetention.EnrollmentMonths);
            var due = closes.AddDays(ParticipantRetention.UnlinkingGraceDays);
            boundaries.AddRange(
            [
                ($"{name} stays visible until its 24 months close", !ParticipantRetention.EnrollmentExpired(end, closes.AddTicks(-1))),
                ($"{name} is hidden as its 24 months close", ParticipantRetention.EnrollmentExpired(end, closes)),
                ($"{name} keeps its participant as its 24 months close",
                    !ParticipantRetention.UnlinkingDue(end, closes) && await KeepsItsParticipantAsync(end, closes)),
                ($"{name} keeps its participant until 31 days after its 24 months",
                    !ParticipantRetention.UnlinkingDue(end, due.AddTicks(-1)) && await KeepsItsParticipantAsync(end, due.AddTicks(-1))),
                ($"{name} is unlinked 31 days after its 24 months",
                    ParticipantRetention.UnlinkingDue(end, due) && !await KeepsItsParticipantAsync(end, due)),
            ]);
        }

        boundaries
            .Selected("retention boundary")
            .Where(boundary => !boundary.Holds)
            .Select(boundary =>
                $"{nameof(ParticipantRetention)} or {nameof(Enrollment)}.{nameof(Enrollment.UnlinkExpiredParticipant)} no longer says that " +
                $"{boundary.Boundary}. The enrollment is hidden at 24 months and unlinked 31 days later, in UTC (ADR 0184)")
            .ShouldHold();
    }

    // Whether a confirmed enrollment that ended at that instant still names its participant after the
    // domain behavior the nightly review calls.
    private static async Task<bool> KeepsItsParticipantAsync(DateTimeOffset endedAt, DateTimeOffset now)
    {
        var (session, _) = Sessions.Published();
        var enrollment = (await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), Sessions.Title, UserId.Generate(), null,
                DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now))
            .ShouldBeSuccess();
        var participant = enrollment.Participant;
        enrollment.UnlinkExpiredParticipant(endedAt, now).ShouldBeSuccess();
        return enrollment.Participant == participant;
    }

    // The code of a file without its whole-line comments, so a sentence about a door is not taken for one.
    private static string Code(string file) => WholeLineComment().Replace(SourceTree.ReadText(file), string.Empty);

    private static IEnumerable<string> Members(string owner, ITypeBase type)
        => type.GetProperties().Select(property => $"{owner}.{property.Name}")
            .Concat(type.GetComplexProperties()
                .SelectMany(complex => Members($"{owner}.{complex.Name}", complex.ComplexType)));

    // A name ending in one of the words, as PascalCase writes it: "Average" and "ScoreSum", never "Summary".
    [GeneratedRegex("(Average|Mean|Sum)(?![a-z])")]
    private static partial Regex AnAggregateOfGrades();

    [GeneratedRegex(@"^\s*//.*$", RegexOptions.Multiline)]
    private static partial Regex WholeLineComment();

    // The enrollment set itself, read past the retention filter: ".Enrollments", never ".VisibleEnrollments(".
    [GeneratedRegex(@"\.Enrollments\b")]
    private static partial Regex TheBareTable();

    [GeneratedRegex("\"ReportOnly\"\\s*:\\s*false", RegexOptions.IgnoreCase)]
    private static partial Regex CleanupTurnedOn();
}
