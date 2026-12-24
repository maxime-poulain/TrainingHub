using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Only live entries persist, and requests that still give a priority for the next session of the training
/// (ADR 0213). Removing one releases both the member and the reservation.
/// </summary>
public sealed class WaitingEntryConfiguration : IEntityTypeConfiguration<WaitingEntry>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<WaitingEntry> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("WaitingEntry");
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id)
            .HasConversion(id => id.Value, value => WaitingEntryId.Create(value))
            .ValueGeneratedNever();
        builder.Property(entry => entry.Member)
            .HasConversion(id => id.Value, value => UserId.Create(value));
        builder.Property(entry => entry.CreatedOn).HasPrecision(7);
        builder.Property(entry => entry.ModifiedOn).HasPrecision(7);
        builder.Property(entry => entry.ExpiresAt).HasPrecision(7);
        builder.Property(entry => entry.RequestedAt).HasPrecision(7);
        builder.Property(entry => entry.PriorityEndsAt).HasPrecision(7);
        builder.Property<TrainingSessionId>("TrainingSessionId")
            .HasConversion(id => id.Value, value => TrainingSessionId.Create(value));
        builder.HasIndex("TrainingSessionId", nameof(WaitingEntry.Member)).IsUnique();
        builder.HasIndex("TrainingSessionId", nameof(WaitingEntry.Position)).IsUnique();
        builder.HasIndex(entry => entry.ExpiresAt);
    }
}
