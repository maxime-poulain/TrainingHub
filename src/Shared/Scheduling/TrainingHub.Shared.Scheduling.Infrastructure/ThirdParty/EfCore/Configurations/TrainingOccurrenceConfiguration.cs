using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps an occurrence of a training session onto its table.
/// </summary>
/// <remarks>
/// An entity inside the session's aggregate, so it carries no row version of its own: the
/// session's is the one every change to an occurrence is checked against.
/// </remarks>
public sealed class TrainingOccurrenceConfiguration : IEntityTypeConfiguration<TrainingOccurrence>
{
    /// <summary>
    /// The entity's private field its history is stored through.
    /// </summary>
    internal const string ReschedulesField = "_reschedules";

    /// <summary>
    /// The entity's private field the places it was moved to are stored through.
    /// </summary>
    internal const string VenueChangesField = "_venueChanges";

    /// <summary>
    /// Maps the occurrence's identifier, its schedule, the seats taken for that occurrence and the histories
    /// of its reschedules and of its places.
    /// </summary>
    public void Configure(EntityTypeBuilder<TrainingOccurrence> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("TrainingOccurrence");
        builder.Property(item => item.PostponedAt).HasPrecision(7);

        builder.HasKey(occurrence => occurrence.Id);
        builder.Property(item => item.ReplacementTrainerId)
            .HasConversion(id => id!.Value, value => TrainerId.Create(value));
        builder.HasIndex(item => item.ReplacementTrainerId);

        // Never generated, and that is what tells a new occurrence from a stored one. The domain
        // hands every occurrence its identifier, and an occurrence is not added through a
        // repository: the tracker finds it in its session's collection. A key it believed it
        // generates itself would make every occurrence found there look already stored, and a new
        // one would be written as an UPDATE of a row that does not exist.
        builder.Property(occurrence => occurrence.Id)
            .HasConversion(id => id.Value, value => TrainingOccurrenceId.Create(value))
            .ValueGeneratedNever()
            .IsRequired();

        builder.Property(occurrence => occurrence.CreatedOn)
            .HasPrecision(7)
            .IsRequired();

        builder.Property(occurrence => occurrence.ModifiedOn)
            .HasPrecision(7);

        // Two moments, so two columns a query can order and compare (ADR 0032).
        builder.ComplexProperty(occurrence => occurrence.Schedule, scheduleBuilder =>
        {
            scheduleBuilder.Property(schedule => schedule.StartsAt)
                .HasColumnName("StartsAt")
                .HasPrecision(7)
                .IsRequired();

            scheduleBuilder.Property(schedule => schedule.EndsAt)
                .HasColumnName("EndsAt")
                .HasPrecision(7)
                .IsRequired();
        });

        // Three counts, so three columns: the room's capacity is held against the occurrence's own count, which
        // differs from the session's once a participant changes seat for one occurrence (ADR 0142).
        builder.ComplexProperty(occurrence => occurrence.Occupancy, occupancyBuilder =>
        {
            occupancyBuilder.Property(occupancy => occupancy.Onsite)
                .HasColumnName("OnsiteSeatsTaken")
                .IsRequired();

            occupancyBuilder.Property(occupancy => occupancy.Remote)
                .HasColumnName("RemoteSeatsTaken")
                .IsRequired();

            // Those of the room's seats that guests keep, which the minimum cannot count on (ADR 0211).
            occupancyBuilder.Property(occupancy => occupancy.OnsiteGuests)
                .HasColumnName("OnsiteGuestSeats")
                .IsRequired();
        });

        // A collection of values made of value objects: one JSON document on the occurrence's own
        // row, rebuilt through the domain's factories (ADR 0107, ADR 0115). Mapped on the field,
        // because the entity exposes a read-only view of it.
        builder.Ignore(occurrence => occurrence.Reschedules);
        builder.Property<List<OccurrenceReschedule>>(ReschedulesField)
            .HasColumnName("Reschedules")
            .HasConversion(
                reschedules => ReschedulesDocument.Write(reschedules),
                json => ReschedulesDocument.Read(json),
                ValueList.Comparer<OccurrenceReschedule>())
            .IsRequired();

        // The same shape for the places it was moved to (ADR 0195).
        builder.Ignore(occurrence => occurrence.VenueChanges);
        builder.Ignore(occurrence => occurrence.ReplacementVenue);
        builder.Property<List<VenueChange>>(VenueChangesField)
            .HasColumnName("VenueChanges")
            .HasConversion(
                changes => VenueChangesDocument.Write(changes),
                json => VenueChangesDocument.Read(json),
                ValueList.Comparer<VenueChange>())
            .IsRequired();
    }
}
