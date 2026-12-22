using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>Keep the approval after the offer is consumed or expires.</summary>
public sealed class LateApprovalConfiguration : IEntityTypeConfiguration<LateApproval>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<LateApproval> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("LateApproval");
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id)
            .HasConversion(id => id.Value, value => LateApprovalId.Create(value))
            .ValueGeneratedNever();
        builder.Property(entry => entry.EnrollmentId)
            .HasConversion(id => id!.Value, value => EnrollmentId.Create(value));
        builder.Property(entry => entry.CreatedOn).HasPrecision(7);
        builder.Property(entry => entry.ModifiedOn).HasPrecision(7);
        builder.Property(entry => entry.Seat)
            .HasConversion(seat => seat.Name, value => DeliveryChoice.FromName(value))
            .HasMaxLength(20);
        builder.Property(entry => entry.ApprovedBy)
            .HasConversion(id => id.Value, value => TrainerId.Create(value));
        builder.Property(entry => entry.OfferId)
            .HasConversion(id => id.Value, value => WaitingEntryId.Create(value));
        builder.Property(entry => entry.ApprovedAt).HasPrecision(7);
        builder.Property(entry => entry.AcceptedAt).HasPrecision(7);
        builder.Property<TrainingSessionId>("TrainingSessionId")
            .HasConversion(id => id.Value, value => TrainingSessionId.Create(value));
        builder.HasIndex(entry => entry.OfferId).IsUnique();
    }
}
