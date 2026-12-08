using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// How a value object reaches its table, and at what precision a moment does.
/// </summary>
/// <remarks>
/// ADR 0032 decides the mapping by shape: one scalar converts, several scalars flatten as a
/// complex property, a collection owns a side table. These rules hold the two halves a scan can
/// check — nothing flattened is owned, nothing collected is JSON. The scan reads the hand-written
/// configurations only: a migration designer file records what the model was, not what it is, and
/// all of them live in <c>Migrations/</c>, beside the folder scanned here rather than inside it.
/// </remarks>
public sealed partial class PersistenceRules
{
    /// <summary>A property being configured, and the member it names.</summary>
    [GeneratedRegex(@"\.Property\(\s*(?<parameter>\w+)\s*=>\s*\k<parameter>\.(?<member>\w+)\s*\)")]
    private static partial Regex ConfiguredProperty { get; }

    /// <summary>
    /// Every moment the model stores, is stored at full precision.
    /// </summary>
    /// <remarks>
    /// ADR 0005 was excused from having a rule on the grounds that what makes it true is a value
    /// surviving a round trip — a question for a database. That half is still
    /// <c>TimestampPrecisionTest</c>'s. The other half is two literals in a hand-written
    /// configuration, and it is the half that broke once: the columns were <c>datetime2(2)</c>,
    /// buckets of ten milliseconds, which silently undid an interceptor reading the clock per
    /// entity. The scan covers every hand-written configuration under <c>EfCore/</c>, not only the
    /// <c>Configurations/</c> folder — the outbox's own timestamps carry the same decision, cite
    /// the same record, and sat outside the older scan. See ADR 0039.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0005",
        "a stored moment keeps every tick it was written with: each audit column declares its precision rather than inheriting one")]
    public void EveryMomentTheModelStores_IsStoredAtFullPrecision() =>
        Configurations()
            .Selected("EF Core configuration file")
            .SelectMany(path => Moments(SourceTree.ReadText(path))
                .Select(moment => (Path: SourceTree.Relative(path), Moment: moment)))
            .Where(entry => !entry.Moment.Declaration.Contains("HasPrecision(7)", StringComparison.Ordinal))
            .Select(entry =>
                $"'{entry.Path}' configures {entry.Moment.Member} without HasPrecision(7). A default " +
                "precision is what let datetime2(2) round two saves onto one value, and nothing said so")
            .ShouldHold();

    /// <summary>
    /// No configuration, flattens a value object as an owned type.
    /// </summary>
    [Fact]
    [ArchitectureRule("0032",
        "a value object flattened into its owner's table is a complex property, never an owned entity")]
    public void NoConfiguration_FlattensAValueObjectAsAnOwnedType() =>
        Configurations()
            .Selected("EF Core configuration file")
            .Where(path => SourceTree.ReadText(path).Contains("OwnsOne(", StringComparison.Ordinal))
            .Select(path =>
                $"'{SourceTree.Relative(path)}' maps a value object with OwnsOne, handing it a shadow " +
                "key and a tracked identity it does not have. ADR 0032 flattens it as a complex property")
            .ShouldHold();

    /// <summary>
    /// Every value object collection, lives in a relational side table.
    /// </summary>
    [Fact]
    [ArchitectureRule("0032",
        "a collection of value objects lives in a relational side table, never in a JSON column")]
    public void EveryValueObjectCollection_LivesInARelationalSideTable() =>
        Configurations()
            .Selected("EF Core configuration file")
            .Select(path => (Path: SourceTree.Relative(path), Text: SourceTree.ReadText(path)))
            .Where(file => OwnsACollectionWithoutNamingItsTable(file.Text)
                           || file.Text.Contains("ToJson(", StringComparison.Ordinal))
            .Select(file =>
                $"'{file.Path}' stores a value object collection without naming its side table, or " +
                "sends one to a JSON column. ADR 0032 keeps collections relational, where their " +
                "columns stay typed, bounded and indexable")
            .ShouldHold();

    /// <summary>
    /// Whether any <c>OwnsMany</c> in the text reaches the next one — or the end — without a
    /// <c>ToTable</c>, which is what leaves the collection's table to convention.
    /// </summary>
    private static bool OwnsACollectionWithoutNamingItsTable(string text)
    {
        for (var index = text.IndexOf("OwnsMany(", StringComparison.Ordinal);
             index >= 0;
             index = text.IndexOf("OwnsMany(", index + 1, StringComparison.Ordinal))
        {
            var next = text.IndexOf("OwnsMany(", index + 1, StringComparison.Ordinal);
            var end = next < 0 ? text.Length : next;

            if (text.IndexOf("ToTable(", index, end - index, StringComparison.Ordinal) < 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Every timestamp a configuration declares, with the text that configures it — up to the next
    /// property, which is where its own fluent chain ends.
    /// </summary>
    private static IEnumerable<(string Member, string Declaration)> Moments(string text)
    {
        var properties = ConfiguredProperty.Matches(text).ToArray();

        for (var index = 0; index < properties.Length; index++)
        {
            var member = properties[index].Groups["member"].Value;

            if (!IsAMoment(member))
            {
                continue;
            }

            var start = properties[index].Index;
            var end = index + 1 < properties.Length ? properties[index + 1].Index : text.Length;

            yield return (member, text[start..end]);
        }
    }

    /// <summary>
    /// The title a trainer cannot reuse, is declared unique by the model, through the complex
    /// property a search reads.
    /// </summary>
    /// <remarks>
    /// Two records meet in one index. ADR 0060 made the title a complex property so a substring
    /// match would translate, and EF Core 10 then refused to index a scalar nested in one — so the
    /// index left the model for a while and only a migration held it. EF Core 11 indexes through a
    /// complex property, and ADR 0099 brought the declaration home.
    /// <para>
    /// Read off the built model rather than the configuration's text: an index the model does not
    /// carry is one the next generated migration would quietly drop, and only the model can say
    /// which properties an index really covers. Building it needs a provider and no server.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0060",
        "a value object whose column a query has to look inside is mapped as a complex property")]
    [ArchitectureRule("0099",
        "the model declares the unique index on (TrainerId, Title) again, through the complex property " +
        "a search reads")]
    public void TheUniqueTitle_IsDeclaredByTheModel_ThroughTheComplexTitle()
    {
        using var context = ModelOnlyContext();

        var training = context.Model.FindEntityType(typeof(Training));

        if (training is null)
        {
            new[] { "Training is not an entity of TrainingContext's model" }.ShouldHold();
            return;
        }

        var violations = new List<string>();

        if (training.FindComplexProperty(nameof(Training.Title)) is null)
        {
            violations.Add(
                "Training.Title is not mapped as a complex property. ADR 0060 maps it as one so " +
                "that a substring match looks inside the column; a converted title is a column EF " +
                "Core can only compare whole, and the administrative search stops translating");
        }

        if (!training.GetIndexes().Any(IsTheUniqueTitleIndex))
        {
            violations.Add(
                "no unique index on Training covers exactly TrainerId and the title's Value. The " +
                "database enforces \"a trainer cannot have two trainings with the same title\" with " +
                "IX_Training_TrainerId_Title; a model that does not declare it is a model whose next " +
                "generated migration drops it, and the pre-check in IUniquenessTitleChecker then " +
                "answers for a race it cannot see (ADR 0099)");
        }

        violations.ShouldHold();
    }

    /// <summary>
    /// The model, is the one its migrations describe.
    /// </summary>
    /// <remarks>
    /// The half of ADR 0099 a reviewer cannot see. Bringing the index into the model needed a
    /// migration whose <c>Up</c> is empty on purpose — every database already carries the index —
    /// and what that migration really carries is the snapshot. A snapshot that drifted from the
    /// model would hand the next <c>dotnet ef migrations add</c> somebody else's change to emit, and
    /// ADR 0005's acceptance check, an empty probe migration, is the same question asked by hand.
    /// <c>HasPendingModelChanges</c> asks it on every build, with no server.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0099",
        "the migrations describe the model exactly: a probe migration generated against it would be empty")]
    public void TheModel_IsTheOneItsMigrationsDescribe()
    {
        using var context = ModelOnlyContext();

        (context.Database.HasPendingModelChanges()
                ? new[]
                {
                    "TrainingContext's model differs from its migrations' snapshot. Generate the " +
                    "migration the change needs, or — where the database already holds what the " +
                    "model now declares — an empty one that carries the snapshot, and say why in it"
                }
                : [])
            .ShouldHold();
    }

    /// <summary>
    /// Whether an index is the unique one over the trainer and the title's single member.
    /// </summary>
    /// <remarks>
    /// Matched on uniqueness and on the exact pair: an index over the same columns that had lost
    /// its uniqueness would look the same in a listing and enforce nothing.
    /// </remarks>
    private static bool IsTheUniqueTitleIndex(IIndex index) =>
        index.IsUnique
        && index.Properties.Count == 2
        && index.Properties[0] is { Name: nameof(Training.TrainerId), DeclaringType: IEntityType }
        && index.Properties[1] is { Name: nameof(TrainingTitle.Value), DeclaringType: IComplexType titleType }
        && titleType.ComplexProperty.Name == nameof(Training.Title);

    /// <summary>
    /// A context built only to read its model: the production provider, an address nothing ever
    /// dials. Model building and the snapshot comparison open no connection.
    /// </summary>
    private static TrainingContext ModelOnlyContext() =>
        new(new DbContextOptionsBuilder<TrainingContext>()
            .UseSqlServer("Server=model-only;Database=model-only")
            .Options);

    /// <summary>
    /// Whether a member name is one of the moments this model stores: the audit pair every
    /// aggregate carries, and the outbox's own instants.
    /// </summary>
    private static bool IsAMoment(string member) =>
        member is "CreatedOn" or "ModifiedOn"
        || member.EndsWith("OnUtc", StringComparison.Ordinal)
        || member.EndsWith("Until", StringComparison.Ordinal);

    private static IEnumerable<string> Configurations() =>
        SourceTree.SourceFiles
            .Select(SourceTree.Relative)
            .Where(path => path.StartsWith(
                "src/TrainingHub.Shared.Infrastructure/ThirdParty/EfCore/",
                StringComparison.Ordinal))
            .Where(path => path.EndsWith("Configuration.cs", StringComparison.Ordinal))
            .Select(path => Path.Combine(SourceTree.RepositoryRoot, path.Replace('/', Path.DirectorySeparatorChar)));
}
