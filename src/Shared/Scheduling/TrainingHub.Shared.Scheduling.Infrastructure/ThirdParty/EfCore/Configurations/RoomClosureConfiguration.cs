using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps a room closure onto its table (ADR 0205).
/// </summary>
/// <remarks>
/// The period is two columns because every booking looks closures up by it. The rooms are one document:
/// the few closures of a period are read whole, then compared in memory.
/// </remarks>
public sealed class RoomClosureConfiguration : AggregateRootTypeConfiguration<RoomClosure, RoomClosureId>
{
    /// <inheritdoc />
    protected override void ConfigureAggregate(EntityTypeBuilder<RoomClosure> builder)
    {
        builder.ToTable("RoomClosure");

        builder.Property(closure => closure.Rooms)
            .HasConversion(rooms => ClosedRoomsDocument.Write(rooms), json => ClosedRoomsDocument.Read(json))
            .IsRequired();

        builder.ComplexProperty(closure => closure.Period, period =>
        {
            period.Property(days => days.StartsAt).HasColumnName("StartsAt").HasPrecision(7).IsRequired();
            period.Property(days => days.EndsAt).HasColumnName("EndsAt").HasPrecision(7).IsRequired();
        });

        builder.ComplexProperty(closure => closure.Reason, reason =>
            reason.Property(text => text.Value)
                .HasColumnName("Reason")
                .HasConversion(text => text, text => StoredValue.Read(ClosureReason.Create(text), "Reason").Value)
                .HasMaxLength(ClosureReason.MaximumLength)
                .IsRequired());

        builder.Property(closure => closure.DeclaredBy)
            .HasConversion(id => id.Value, value => UserId.Create(value))
            .IsRequired();
        builder.Property(closure => closure.DeclaredAt).HasPrecision(7).IsRequired();
        builder.Property(closure => closure.LiftedBy)
            .HasConversion(id => id!.Value, value => UserId.Create(value));
        builder.Property(closure => closure.LiftedAt).HasPrecision(7);

        // What every booking of a managed room asks: the closures not over yet.
        builder.HasIndex(closure => closure.Period.EndsAt);
    }
}
