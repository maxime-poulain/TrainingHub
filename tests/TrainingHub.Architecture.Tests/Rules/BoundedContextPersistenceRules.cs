using Microsoft.EntityFrameworkCore;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What makes a bounded context's persistence its own: a schema, a ledger of migrations and a unit
/// of work.
/// </summary>
/// <remarks>
/// ADR 0114 gives each bounded context a context, a schema and a unit of work of its own, in the
/// database every context shares. The shared database is held by
/// <c>Registration_RunsInOneAmbientTransaction</c>, which reads every context's registration; the
/// rules here hold what is not shared.
/// </remarks>
public sealed class BoundedContextPersistenceRules
{
    private const string SchedulingRegistration =
        "src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Infrastructure/Extensions/SchedulingServiceCollectionExtensions.cs";

    private const string SchedulingUnitOfWorkPort =
        "src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Domain/ISchedulingUnitOfWork.cs";

    /// <summary>
    /// The Scheduling model, lives in its own schema.
    /// </summary>
    /// <remarks>
    /// Two claims, read from two places because they are made in two places. The tables are placed
    /// by the model, so the built model is asked for the schema of each. The history of the
    /// migrations is placed by the provider's options, where the context is registered, and a
    /// model cannot see it: left out, the migrations of Scheduling would be listed in the ledger
    /// the Catalog and Identity already share, and the schema would hold everything of the context
    /// except the record of how it got there.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0114",
        "every table of a bounded context is in that context's schema, and so is the history of its migrations")]
    public void TheSchedulingModel_LivesInItsOwnSchema()
    {
        using var context = new SchedulingDbContext(new DbContextOptionsBuilder<SchedulingDbContext>()
            .UseSqlServer("Server=model-only;Database=model-only")
            .Options);

        context.Model.GetEntityTypes()
            .Selected("entity of the Scheduling model")
            .Where(entity => entity.GetSchema() != SchedulingDbContext.Schema)
            .Select(entity =>
                $"{entity.ClrType.Name} is mapped to the table '{entity.GetSchema() ?? "dbo"}.{entity.GetTableName()}'. " +
                $"A table of Scheduling lives in the '{SchedulingDbContext.Schema}' schema, where the " +
                "database itself says whose it is")
            .Concat(Code(SchedulingRegistration).Any(line =>
                    line.Contains("MigrationsHistoryTable(", StringComparison.Ordinal))
                && Code(SchedulingRegistration).Any(line =>
                    line.Contains("SchedulingDbContext.Schema", StringComparison.Ordinal))
                ? []
                : new[]
                {
                    $"'{SchedulingRegistration}' no longer places the migrations history in " +
                    "SchedulingDbContext.Schema. The context's migrations would be recorded in the " +
                    "ledger of another context's, in the default schema"
                })
            .ShouldHold();
    }

    /// <summary>
    /// No Scheduling type, asks for the bare unit of work.
    /// </summary>
    /// <remarks>
    /// A host serves every context, so a scope holds a unit of work per context, and the kernel's
    /// <c>IUnitOfWork</c> resolves to the Catalog's. A Scheduling use case that asked for it would
    /// compile, run, and commit nothing it staged. <c>ISchedulingUnitOfWork</c> is the same contract
    /// under the name that says which session is saved; its own declaration is the one file that
    /// has to name the contract it extends.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0114",
        "a Scheduling use case commits through ISchedulingUnitOfWork, and no Scheduling type asks for the bare IUnitOfWork")]
    public void NoSchedulingType_AsksForTheBareUnitOfWork() =>
        SourceTree.SourceFiles
            .Select(SourceTree.Relative)
            .Where(file => file.StartsWith("src/", StringComparison.Ordinal)
                           && file.Contains("/Scheduling/", StringComparison.Ordinal))
            .Where(file => file != SchedulingUnitOfWorkPort)
            .Selected("source file of the Scheduling context")
            .Where(file => Code(file).Any(line =>
                line.Split(' ', '(', ',', '<', '>', ')').Contains("IUnitOfWork", StringComparer.Ordinal)))
            .Select(file =>
                $"'{file}' names IUnitOfWork. In a host that serves both contexts that is the " +
                "Catalog's unit of work: what Scheduling staged would never be written. Ask for " +
                "ISchedulingUnitOfWork")
            .ShouldHold();

    /// <summary>
    /// Every bounded context, maps an outbox of its own.
    /// </summary>
    /// <remarks>
    /// A fact is atomic with the change behind it only when the save that commits the change is the
    /// save that writes the fact (ADR 0002), and each context saves through its own context. So
    /// each context's model carries the envelope and the delivery ledger, in that context's schema:
    /// the Catalog's in the default one, Scheduling's in <c>scheduling</c>. Read from the models
    /// themselves, built without a connection, because <c>ApplyOutbox()</c> is one line in an
    /// <c>OnModelCreating</c> that nothing else would miss.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0132",
        "each bounded context stages the facts it publishes in an outbox of its own, mapped by its own context in its own schema")]
    public void EveryBoundedContext_MapsAnOutboxOfItsOwn()
    {
        using var catalog = new TrainingContext(new DbContextOptionsBuilder<TrainingContext>()
            .UseSqlServer("Server=model-only;Database=model-only")
            .Options);
        using var scheduling = new SchedulingDbContext(new DbContextOptionsBuilder<SchedulingDbContext>()
            .UseSqlServer("Server=model-only;Database=model-only")
            .Options);

        (DbContext Context, string? Schema)[] contexts = [(catalog, null), (scheduling, SchedulingDbContext.Schema)];
        Type[] tables = [typeof(OutboxMessage), typeof(OutboxMessageConsumer)];

        contexts
            .Selected("bounded context's own context")
            .SelectMany(entry => tables.Select(table => (
                Owner: entry.Context.GetType().Name,
                entry.Schema,
                Table: table.Name,
                Mapped: entry.Context.Model.FindEntityType(table))))
            .Where(entry => entry.Mapped is null || entry.Mapped.GetSchema() != entry.Schema)
            .Select(entry => entry.Mapped is null
                ? $"{entry.Owner} maps no {entry.Table}. A fact its unit of work stages would sit in " +
                  "a change tracker whose save never writes it; its model calls ApplyOutbox()"
                : $"{entry.Owner} maps {entry.Table} in the schema '{entry.Mapped.GetSchema() ?? "dbo"}' " +
                  $"rather than its own, '{entry.Schema ?? "dbo"}'. A context's facts sit where its tables do")
            .ShouldHold();
    }

    /// <summary>
    /// Every outbox, refuses a write from a stale claim.
    /// </summary>
    /// <remarks>
    /// A worker whose lease lapsed still holds the envelope it claimed, and saves it by identifier
    /// unless the model says that the claim is part of what was read. Without the two concurrency
    /// tokens its late success or failure replaces the claim of the worker that took the message
    /// over, and no build or SQLite test would notice.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0228",
        "a worker claims a message when it is about to deliver it, keeps the claim while it delivers, and records nothing once another worker has claimed the message")]
    public void EveryOutbox_RefusesAWriteFromAStaleClaim()
    {
        using var catalog = new TrainingContext(new DbContextOptionsBuilder<TrainingContext>()
            .UseSqlServer("Server=model-only;Database=model-only")
            .Options);
        using var scheduling = new SchedulingDbContext(new DbContextOptionsBuilder<SchedulingDbContext>()
            .UseSqlServer("Server=model-only;Database=model-only")
            .Options);

        DbContext[] contexts = [catalog, scheduling];
        string[] claim = [nameof(OutboxMessage.ClaimedBy), nameof(OutboxMessage.ClaimedUntil)];

        contexts
            .Selected("bounded context's own context")
            .SelectMany(context => claim.Select(property => (
                Owner: context.GetType().Name,
                Property: property,
                Mapped: context.Model.FindEntityType(typeof(OutboxMessage))?.FindProperty(property))))
            .Where(entry => entry.Mapped is not { IsConcurrencyToken: true })
            .Select(entry =>
                $"{entry.Owner} does not map OutboxMessage.{entry.Property} as a concurrency token. A " +
                "worker whose claim lapsed would overwrite the claim of the worker that took the message")
            .ShouldHold();
    }

    /// <summary>
    /// Every publisher, names the unit of work of its context.
    /// </summary>
    /// <remarks>
    /// The other half of the outbox's atomicity: the outbox a fact is staged in is chosen by the
    /// unit of work a handler names. A Scheduling type that asked for the Catalog's publisher would
    /// stage its fact in a change tracker its own save never reads. Everything outside Scheduling
    /// commits through the kernel's <c>IUnitOfWork</c> — the Catalog, and the account's facts,
    /// which ride its transaction (ADR 0040) — so that is the publisher it names. Read from the
    /// constructors, which is where a dependency is asked for.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0132",
        "a publisher names the unit of work whose save commits the fact")]
    public void EveryPublisher_NamesTheUnitOfWorkOfItsContext() =>
        Solution.Backend.DeclaredTypes()
            .SelectMany(type => type.GetConstructors()
                .SelectMany(constructor => constructor.GetParameters())
                .Select(parameter => (Type: type, Asked: parameter.ParameterType)))
            .Where(dependency => dependency.Asked.IsGenericType
                                 && dependency.Asked.GetGenericTypeDefinition() == typeof(IIntegrationEventPublisher<>))
            .Selected("constructor that asks for a publisher")
            .Where(dependency => dependency.Asked.GenericTypeArguments[0] != UnitOfWorkOf(dependency.Type))
            .Select(dependency =>
                $"{dependency.Type.FullName} asks for IIntegrationEventPublisher<" +
                $"{dependency.Asked.GenericTypeArguments[0].Name}> where its context commits through " +
                $"{UnitOfWorkOf(dependency.Type).Name}. Its facts would be staged where its save never looks")
            .Distinct()
            .ShouldHold();

    private static Type UnitOfWorkOf(Type type) =>
        type.Namespace!.Contains(".Scheduling.", StringComparison.Ordinal)
            ? typeof(ISchedulingUnitOfWork)
            : typeof(IUnitOfWork);

    /// <summary>A file's lines, trimmed and stripped of whole-line comments.</summary>
    private static string[] Code(string relativePath) =>
    [
        .. SourceTree
            .ReadText(Path.Combine(SourceTree.RepositoryRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)))
            .Split('\n')
            .Select(line => line.TrimStart())
            .Where(line => !line.StartsWith("//", StringComparison.Ordinal)
                && !line.StartsWith("///", StringComparison.Ordinal))
    ];
}
