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
    }
}
