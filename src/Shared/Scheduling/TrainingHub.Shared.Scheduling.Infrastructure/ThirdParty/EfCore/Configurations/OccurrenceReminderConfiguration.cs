using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Reminders;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps the reminder ledger to its table in Scheduling's schema (ADR 0140).
/// </summary>
public sealed class OccurrenceReminderConfiguration : IEntityTypeConfiguration<OccurrenceReminder>
{
    /// <summary>
    /// Configures the ledger's table.
    /// </summary>
    /// <param name="builder">The builder for the ledger's lines.</param>
    public void Configure(EntityTypeBuilder<OccurrenceReminder> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("OccurrenceReminder");

        // The key is what a line joins, and it is the idempotency of the whole feature: the
        // database refuses a second line for the same enrollment, occurrence and start, whichever
        // host writes it. No foreign key: a line outlives nothing it could protect, and an
        // occurrence removed or an enrollment ended simply leaves a line nobody asks about.
        builder.HasKey(reminder => new { reminder.EnrollmentId, reminder.TrainingOccurrenceId, reminder.StartsAt });

        builder.Property(reminder => reminder.EnrollmentId)
            .HasConversion(id => id.Value, value => EnrollmentId.Create(value))
            .ValueGeneratedNever()
            .IsRequired();

        builder.Property(reminder => reminder.TrainingOccurrenceId)
            .HasConversion(id => id.Value, value => TrainingOccurrenceId.Create(value))
            .ValueGeneratedNever()
            .IsRequired();

        builder.Property(reminder => reminder.StartsAt)
            .HasPrecision(7)
            .IsRequired();

        builder.Property(reminder => reminder.Waived)
            .IsRequired();

        builder.Property(reminder => reminder.RecordedOn)
            .HasPrecision(7)
            .IsRequired();
    }
}
