using System.Reflection;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Reminders;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// How a value object reaches its table, and at what precision a moment does.
/// </summary>
/// <remarks>
/// ADR 0032 decides the mapping by shape: one scalar converts, several scalars flatten as a
/// complex property; ADR 0107 sends a collection to a JSON complex collection where 0032 had it
/// own a side table; ADR 0115 adds the value object made of value objects, one JSON document its
/// factories rebuild. These rules hold the halves a scan can check — nothing flattened is
/// owned, nothing collected is owned either, and no document holds or skips the domain. The scan
/// reads the hand-written
/// configurations only: a migration designer file records what the model was, not what it is, and
/// all of them live in <c>Migrations/</c>, beside the folder scanned here rather than inside it.
/// </remarks>
public sealed partial class PersistenceRules
{
    private const string SchedulingMappings =
        "src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Infrastructure/ThirdParty/EfCore/";

    /// <summary>Check the SQL Server model, including the names of the JSON columns.</summary>
    [Fact]
    [ArchitectureRule("0193",
        "Scheduling maps flat business values as complex properties and flat histories as JSON complex collections while preserving validation and stored names")]
    public void SchedulingValues_KeepTheirComplexMappings()
    {
        using var context = SchedulingModelOnlyContext();
        var expected = new (Type Owner, string Member, string? JsonColumn)[]
        {
            (typeof(TrainingSession), nameof(TrainingSession.MinimumParticipants), null),
            (typeof(Enrollment), nameof(Enrollment.AgreedTitle), null),
            (typeof(Enrollment), "_seatChanges", "SeatChanges"),
            (typeof(Enrollment), "_declinedOccurrences", "DeclinedOccurrences"),
            (typeof(TrainerCalendar), "_unavailabilities", "Unavailabilities"),
            (typeof(FeedbackRight), "_warnings", "Warnings")
        };

        expected.Selected("Scheduling value")
            .Where(item => context.Model.FindEntityType(item.Owner)?.FindComplexProperty(item.Member) is not { } property
                || property.IsCollection != (item.JsonColumn is not null)
                || property.ComplexType.GetContainerColumnName() != item.JsonColumn)
            .Select(item => $"{item.Owner.Name}.{item.Member} needs a complex mapping with the existing column name")
            .ShouldHold();
    }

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
            .Where(entry => !entry.Moment.Declaration.Contains("HasPrecision(7)", StringComparison.Ordinal)
                && !entry.Moment.Declaration.Contains(".Metadata.SetPrecision(7)", StringComparison.Ordinal))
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
    /// No configuration, owns a collection of value objects.
    /// </summary>
    /// <remarks>
    /// Replaces the rule that held the opposite — every collection in a side table — because the
    /// owned mapping it defended lost data: an owned row is an entity, the domain hands every
    /// training the same static <c>Topic</c> instances, and one change tracker cannot hold one
    /// instance as the row of two trainings, so whichever saved second came back without topics.
    /// A complex collection has no identity to collide on. EF Core stores one only in a JSON
    /// column and refuses the model otherwise, so the absence of <c>OwnsMany</c> is the whole of
    /// what a scan has left to check (ADR 0107).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0107",
        "a collection of value objects is a complex collection in a JSON column, never an owned entity with an identity of its own")]
    public void NoConfiguration_OwnsACollectionOfValueObjects() =>
        Configurations()
            .Selected("EF Core configuration file")
            .Where(path => SourceTree.ReadText(path).Contains("OwnsMany(", StringComparison.Ordinal))
            .Select(path =>
                $"'{SourceTree.Relative(path)}' maps a collection with OwnsMany, which gives each value " +
                "a tracked identity: two owners holding the same instance cannot both be saved, and " +
                "the second loses it without an error. ADR 0107 maps it as a JSON complex collection")
            .ShouldHold();

    /// <summary>
    /// No converter, answers null for a value the domain refuses.
    /// </summary>
    /// <remarks>
    /// A converter that rebuilds a value object through its factory has to do something with a
    /// refusal, and <c>null!</c> is the shortest thing that compiles: it tells the compiler a value
    /// is there and hands the aggregate a null its type says it cannot hold. The converters fail
    /// through <c>StoredValue.Read</c> instead, which names the column (ADR 0107).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0107",
        "a stored value the domain refuses fails the read and names its column, never comes back as a null the type forbids")]
    public void NoConverter_AnswersNullForAValueTheDomainRefuses() =>
        Configurations()
            .Selected("EF Core configuration file")
            .SelectMany(path => SourceTree.ReadLines(path)
                .Select((line, index) => (Path: SourceTree.Relative(path), Line: index + 1, Text: line)))
            .Where(entry => entry.Text.Contains("=> null!", StringComparison.Ordinal))
            .Select(entry =>
                $"'{entry.Path}' line {entry.Line} answers null! from a mapping. A refused value read " +
                "back as null surfaces far from its row; StoredValue.Read fails the read and names the column")
            .ShouldHold();

    /// <summary>
    /// No stored document, holds a domain type.
    /// </summary>
    /// <remarks>
    /// A document is written from a storage shape the mapping declares, and the shape is the
    /// contract with the rows already written. A shape that held a value object or a typed
    /// identifier would hand that contract to the domain: renaming a property there would change
    /// what is stored, with no migration and no snapshot to say so (ADR 0115).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0115",
        "what is serialized is a storage shape of plain parts, never the domain type")]
    public void NoStoredDocument_HoldsADomainType() =>
        Solution.Infrastructures.SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.Name.StartsWith("Stored", StringComparison.Ordinal)
                           && type.GetMethod("<Clone>$") is not null)
            .Selected("storage shape")
            .SelectMany(shape => shape.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(part => PartsOf(part.PropertyType).Any(DeclaredByTheDomain))
                .Select(part =>
                    $"{shape.Name}.{part.Name} is a {part.PropertyType.Name}, a type the domain declares. " +
                    "A storage shape holds text, numbers, moments and other storage shapes, so the " +
                    "stored format changes only where somebody edits the shape on purpose"))
            .ShouldHold();

    /// <summary>
    /// Every stored document, is rebuilt through the domain's factories.
    /// </summary>
    /// <remarks>
    /// The other half of the same decision, and the reason the columns are documents at all:
    /// reading one runs the factories, so a row the domain refuses fails the read and names its
    /// column instead of loading as a value nothing could have built. Each document's file is
    /// asked for the two calls that make it so (ADR 0107, ADR 0115).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0115",
        "a value object made of value objects is stored as one JSON document, rebuilt through the domain's factories")]
    public void EveryStoredDocument_IsRebuiltThroughTheDomainsFactories() =>
        SourceTree.SourceFiles
            .Select(SourceTree.Relative)
            .Where(path => path.StartsWith(SchedulingMappings + "Documents/", StringComparison.Ordinal))
            .Where(path => path.EndsWith("Document.cs", StringComparison.Ordinal))
            .Selected("stored document")
            .SelectMany(path => new[]
                {
                    ("StoredDocument.Read<", "does not read its column through StoredDocument.Read, so a " +
                        "column that holds something else would not fail naming it"),
                    ("StoredValue.Read(", "does not rebuild what it read through StoredValue.Read, so a " +
                        "value the domain refuses would not fail the read"),
                }
                .Where(call => !SourceTree
                    .ReadText(Path.Combine(SourceTree.RepositoryRoot, path.Replace('/', Path.DirectorySeparatorChar)))
                    .Contains(call.Item1, StringComparison.Ordinal))
                .Select(call => $"'{path}' {call.Item2}"))
            .ShouldHold();

    /// <summary>A type and every type it is built from: the element of a list, the value of a nullable.</summary>
    private static IEnumerable<Type> PartsOf(Type type) =>
        type.IsGenericType
            ? type.GetGenericArguments().SelectMany(PartsOf)
            : [type];

    private static bool DeclaredByTheDomain(Type type) =>
        type.Assembly == Solution.Kernel || Solution.Domains.Contains(type.Assembly);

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
    /// <c>HasPendingModelChanges</c> asks it on every build, with no server — of every context
    /// that has migrations, the Scheduling one included since it has a model (ADR 0114).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0099",
        "the migrations describe the model exactly: a probe migration generated against it would be empty")]
    public void TheModel_IsTheOneItsMigrationsDescribe()
    {
        using var catalog = ModelOnlyContext();
        using var scheduling = SchedulingModelOnlyContext();

        new DbContext[] { catalog, scheduling }
            .Selected("context with migrations")
            .Where(context => context.Database.HasPendingModelChanges())
            .Select(context =>
                $"{context.GetType().Name}'s model differs from its migrations' snapshot. Generate the " +
                "migration the change needs, or — where the database already holds what the " +
                "model now declares — an empty one that carries the snapshot, and say why in it")
            .ShouldHold();
    }

    /// <summary>
    /// The reminder ledger, is keyed by the enrollment, the occurrence and the start.
    /// </summary>
    /// <remarks>
    /// The key is the whole mechanism that keeps a reminder from being staged twice: two hosts, or
    /// two polls, that record the same reminder meet on it, and the database refuses the second.
    /// The start belongs to it because a moved occurrence is owed a reminder of its new start
    /// (ADR 0140). Read from the model the migrations are generated from.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0140", "its key is the enrollment, the occurrence and the start")]
    public void TheReminderLedger_IsKeyedByEnrollmentOccurrenceAndStart()
    {
        using var scheduling = SchedulingModelOnlyContext();

        var key = scheduling.Model.FindEntityType(typeof(OccurrenceReminder))?.FindPrimaryKey();

        key.Should().NotBeNull("the reminder ledger is a table of Scheduling's own (ADR 0140)");
        key.Properties.Select(property => property.Name).Should().BeEquivalentTo(
            [nameof(OccurrenceReminder.EnrollmentId), nameof(OccurrenceReminder.TrainingOccurrenceId), nameof(OccurrenceReminder.StartsAt)],
            "a second line for the same enrollment, occurrence and start is what the database must refuse (ADR 0140)");
    }

    /// <summary>
    /// The follow-up ledger, is keyed by the occurrence, its postponement and whom it was for.
    /// </summary>
    /// <remarks>
    /// The key is what stages each message once whichever host polls. The instant of the
    /// postponement belongs to it because an occurrence dated and then postponed again starts a new
    /// wait (ADR 0197).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0197", "each is recorded once per postponement in a ledger the database keys")]
    public void ThePendingDateLedger_IsKeyedByOccurrencePostponementAndReader()
    {
        using var scheduling = SchedulingModelOnlyContext();

        var key = scheduling.Model.FindEntityType(typeof(PendingDateFollowUp))?.FindPrimaryKey();

        key.Should().NotBeNull("the follow-up ledger is a table of Scheduling's own (ADR 0197)");
        key.Properties.Select(property => property.Name).Should().BeEquivalentTo(
            [nameof(PendingDateFollowUp.TrainingOccurrenceId), nameof(PendingDateFollowUp.PostponedAt), nameof(PendingDateFollowUp.Escalated)],
            "a second message about the same postponement to the same reader is what the database must refuse (ADR 0197)");
    }

    /// <summary>
    /// The survey reminder ledger, is keyed by the survey and names nobody.
    /// </summary>
    /// <remarks>
    /// The key is what sends the reminders of a survey once whichever host polls. A line that named a participant
    /// would say who had not answered, and the lines missing beside it who had (ADR 0221).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0221", "from a ledger that names the survey and nobody")]
    public void TheFeedbackReminderLedger_IsKeyedByTheSurveyAndNamesNobody()
    {
        using var scheduling = SchedulingModelOnlyContext();

        var line = scheduling.Model.FindEntityType(typeof(FeedbackReminder));

        line.Should().NotBeNull("the survey reminder ledger is a table of Scheduling's own (ADR 0221)");
        line.FindPrimaryKey()!.Properties.Select(property => property.Name).Should().Equal(
            [nameof(FeedbackReminder.FeedbackSurveyId)],
            "a second line for the same survey is what the database must refuse (ADR 0221)");
        line.GetProperties().Select(property => property.Name).Should().BeEquivalentTo(
            [nameof(FeedbackReminder.FeedbackSurveyId), nameof(FeedbackReminder.RecordedOn)],
            "a line that names a participant would say who had not answered (ADR 0221)");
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
    /// The Scheduling context built only to read its model, like <see cref="ModelOnlyContext"/>.
    /// </summary>
    private static SchedulingDbContext SchedulingModelOnlyContext() =>
        new(new DbContextOptionsBuilder<SchedulingDbContext>()
            .UseSqlServer("Server=model-only;Database=model-only")
            .Options);

    /// <summary>
    /// Whether a member name is one of the moments this model stores: the audit pair every
    /// aggregate carries and the first publication of a training (ADR 0226), the outbox's own
    /// instants, and the instants the Scheduling domain names for what they bound — <c>StartsAt</c>, <c>EndsAt</c>, <c>OpensAt</c>, <c>ClosesAt</c>.
    /// </summary>
    private static bool IsAMoment(string member) =>
        member is "CreatedOn" or "ModifiedOn" or "FirstPublishedOn"
        || member.EndsWith("OnUtc", StringComparison.Ordinal)
        || member.EndsWith("Until", StringComparison.Ordinal)
        || member.EndsWith("At", StringComparison.Ordinal);

    private static IEnumerable<string> Configurations() =>
        SourceTree.SourceFiles
            .Select(SourceTree.Relative)
            .Where(path =>
                path.StartsWith("src/Shared/TrainingHub.Shared.Infrastructure/ThirdParty/EfCore/", StringComparison.Ordinal)
                || path.StartsWith(
                    "src/Shared/Catalog/TrainingHub.Shared.Catalog.Infrastructure/ThirdParty/EfCore/",
                    StringComparison.Ordinal)
                || path.StartsWith(SchedulingMappings, StringComparison.Ordinal))
            .Where(path => path.EndsWith("Configuration.cs", StringComparison.Ordinal))
            .Select(path => Path.Combine(SourceTree.RepositoryRoot, path.Replace('/', Path.DirectorySeparatorChar)));
}
