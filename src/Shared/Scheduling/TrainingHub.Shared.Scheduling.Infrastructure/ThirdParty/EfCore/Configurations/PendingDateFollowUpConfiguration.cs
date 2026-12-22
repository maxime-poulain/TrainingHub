using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Reminders;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps the follow-up ledger to its table in Scheduling's schema (ADR 0197).
/// </summary>
public sealed class PendingDateFollowUpConfiguration : IEntityTypeConfiguration<PendingDateFollowUp>
{
    /// <summary>Configures the ledger's table.</summary>
    /// <param name="builder">The builder for the ledger's lines.</param>
    public void Configure(EntityTypeBuilder<PendingDateFollowUp> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("PendingDateFollowUp");

        // No foreign key, as for the reminder ledger: a line outlives nothing it could protect.
        builder.HasKey(line => new { line.TrainingOccurrenceId, line.PostponedAt, line.Escalated });

        builder.Property(line => line.TrainingOccurrenceId)
            .HasConversion(id => id.Value, value => TrainingOccurrenceId.Create(value))
            .ValueGeneratedNever()
            .IsRequired();

        builder.Property(line => line.PostponedAt).HasPrecision(7).IsRequired();
        builder.Property(line => line.Escalated).IsRequired();
        builder.Property(line => line.RecordedOn).HasPrecision(7).IsRequired();
    }
}
