using TrainingHub.Shared.Domain.TrainingCatalog.Trainers;
using TrainingHub.Shared.Domain.TrainingCatalog.Trainings;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using Microsoft.EntityFrameworkCore;

namespace TrainingHub.TrainingCatalog.Infrastructure.ThirdParty.EfCore;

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
    /// (ADR 0108).
    /// </remarks>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TrainingContext).Assembly);
        modelBuilder.ApplyOutbox();
    }
}
