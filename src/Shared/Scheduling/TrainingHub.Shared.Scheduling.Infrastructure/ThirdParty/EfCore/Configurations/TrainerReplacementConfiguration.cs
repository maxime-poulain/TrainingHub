using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>Stores an invitation and its immutable selection under the session's version.</summary>
public sealed class TrainerReplacementConfiguration : IEntityTypeConfiguration<TrainerReplacement>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<TrainerReplacement> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("TrainerReplacement");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).HasConversion(id => id.Value, id => TrainerReplacementId.Create(id)).ValueGeneratedNever();
        builder.Property(item => item.CandidateId).HasConversion(id => id.Value, id => TrainerId.Create(id));
        builder.Property(item => item.RequestedBy).HasConversion(id => id.Value, id => UserId.Create(id));
        builder.Property(item => item.CreatedOn).HasPrecision(7);
        builder.Property(item => item.ModifiedOn).HasPrecision(7);
        builder.Property(item => item.RequestedAt).HasPrecision(7);
        builder.Property(item => item.ExpiresAt).HasPrecision(7);
        builder.Property(item => item.AnsweredAt).HasPrecision(7);
        builder.Property(item => item.Outcome).HasMaxLength(32);
        builder.HasIndex(item => item.CandidateId);
        builder.HasIndex(item => new { item.Outcome, item.ExpiresAt });
        builder.ComplexProperty(item => item.ProposedSchedule, schedule =>
        {
            schedule.IsRequired(false);
            schedule.Property(item => item.StartsAt).HasColumnName("ProposedStart").HasPrecision(7);
            schedule.Property(item => item.EndsAt).HasColumnName("ProposedEnd").HasPrecision(7);
        });
        builder.Ignore(item => item.Selection);
        builder.Property<List<TrainingOccurrenceId>>("_selection").HasColumnName("Selection")
            .HasConversion(items => StoredDocument.Write(items.ConvertAll(id => id.Value)),
                json => StoredDocument.Read<List<Guid>>(json, "Selection").ConvertAll(id => TrainingOccurrenceId.Create(id)),
                ValueList.Comparer<TrainingOccurrenceId>()).IsRequired();
    }
}
