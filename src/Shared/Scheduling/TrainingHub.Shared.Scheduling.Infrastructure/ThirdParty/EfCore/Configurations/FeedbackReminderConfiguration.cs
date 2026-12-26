using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Reminders;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps the survey reminder ledger to its table in Scheduling's schema (ADR 0221).
/// </summary>
public sealed class FeedbackReminderConfiguration : IEntityTypeConfiguration<FeedbackReminder>
{
    /// <summary>Configures the ledger's table.</summary>
    /// <param name="builder">The builder for the ledger's lines.</param>
    public void Configure(EntityTypeBuilder<FeedbackReminder> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("FeedbackReminder");

        // No foreign key, as for the other two ledgers: a line outlives nothing it could protect.
        builder.HasKey(line => line.FeedbackSurveyId);

        builder.Property(line => line.FeedbackSurveyId)
            .HasConversion(id => id.Value, value => FeedbackSurveyId.Create(value))
            .ValueGeneratedNever()
            .IsRequired();

        builder.Property(line => line.RecordedOn).HasPrecision(7).IsRequired();
    }
}
