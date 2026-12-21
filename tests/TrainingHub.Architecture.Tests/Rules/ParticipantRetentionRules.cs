using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Scheduling.Infrastructure.Retention;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What expiry does to the lists, to the stored model and to the nightly review (ADR 0170).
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
    /// Turning <c>ReportOnly</c> off removes sheet details for good, and the financial retention
    /// decision it depends on is still open (OPEN-15). The default therefore reports, and no
    /// settings file in the repository switches it off on a host's behalf.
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
                "deployment owner turns cleanup on, once OPEN-15 is decided (ADR 0170)")
            .Concat(defaultViolations)
            .ShouldHold();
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
