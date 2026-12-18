using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;

namespace TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;

/// <summary>
/// The EF Core session over the trainer and training tables.
/// </summary>
public sealed class TrainingContext(DbContextOptions<TrainingContext> options) : DbContext(options)
{
    /// <summary>
    /// The trainings table.
    /// </summary>
    public DbSet<Training> Trainings { get; set; } = null!;

    /// <summary>
    /// The trainers table.
    /// </summary>
    public DbSet<Trainer> Trainers { get; set; } = null!;

    /// <summary>
    /// The collation a training's title is compared under on SQL Server: case-insensitive, so the
    /// unique index on a trainer's titles holds the rule the model states, that two titles differing
    /// only by case are one title (ADR 0154).
    /// </summary>
    /// <remarks>
    /// The server's default until it was written here, which held only as long as the server was
    /// installed with a case-insensitive default. Declared on the column, it travels with the
    /// migrations to any server.
    /// </remarks>
    public const string TitleCollation = "SQL_Latin1_General_CP1_CI_AS";

    /// <summary>
    /// Applies every configuration in this assembly, and maps the outbox into this context.
    /// </summary>
    /// <remarks>
    /// Two calls, because they answer two different questions. The scan finds what this context's
    /// own assembly declares. The outbox is shared machinery this context hosts, so it is asked
    /// for by name: its tables must be written by the same save as the aggregates, and a mapping
    /// reached by a scan would leave the model silently the day it lived in another assembly
    /// (ADR 0109).
    /// </remarks>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TrainingContext).Assembly);
        modelBuilder.ApplyOutbox();

        // A collation names something one provider has: SQL Server's is declared, and the SQLite
        // the unit suites run on, which knows none of SQL Server's names, compares as it always
        // has. The rule it holds is proven against SQL Server itself (ADR 0154).
        if (Database.IsSqlServer())
        {
            modelBuilder.Entity<Training>()
                .ComplexProperty(training => training.Title)
                .Property(title => title.Value)
                .UseCollation(TitleCollation);
        }
    }
}
