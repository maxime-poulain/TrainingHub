using Microsoft.EntityFrameworkCore;
using TrainingHub.Architecture.Tests.Framework;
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
