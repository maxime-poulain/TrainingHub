using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps the trainer calendar aggregate onto its table.
/// </summary>
public sealed class TrainerCalendarConfiguration : AggregateRootTypeConfiguration<TrainerCalendar, TrainerId>
{
    /// <summary>
    /// The aggregate's private field its commitments are stored through.
    /// </summary>
    public const string CommitmentsField = "_commitments";

    /// <summary>Mapped declaration field for private read projections.</summary>
    public const string UnavailabilitiesField = "_unavailabilities";

    /// <summary>
    /// Maps the calendar's key under the name of what it identifies, and its commitments.
    /// </summary>
    protected override void ConfigureAggregate(EntityTypeBuilder<TrainerCalendar> builder)
    {
        builder.ToTable("TrainerCalendar");

        // The calendar is identified by its trainer, so the key says so: there is one
        // row per trainer because the primary key is the trainer.
        builder.Property(calendar => calendar.Id)
            .HasColumnName("TrainerId");

        // A collection of values made of value objects: one JSON document on the calendar's own
        // row, rebuilt through the domain's factories (ADR 0107, ADR 0115). On the row, so that
        // every reservation rewrites it and the row version settles two of them racing for one
        // slot. Mapped on the field, because the aggregate exposes a read-only view of it.
        builder.Ignore(calendar => calendar.Unavailabilities);
        builder.Property<List<Unavailability>>(UnavailabilitiesField)
            .HasColumnName("Unavailabilities")
            .HasConversion(
                intervals => UnavailabilitiesDocument.Write(intervals),
                json => UnavailabilitiesDocument.Read(json),
                ValueList.Comparer<Unavailability>())
            .IsRequired();

        builder.Ignore(calendar => calendar.Commitments);
        builder.Property<List<CalendarCommitment>>(CommitmentsField)
            .HasColumnName("Commitments")
            .HasConversion(
                commitments => CommitmentsDocument.Write(commitments),
                json => CommitmentsDocument.Read(json),
                ValueList.Comparer<CalendarCommitment>())
            .IsRequired();
    }
}
