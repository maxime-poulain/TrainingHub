using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps the training session aggregate onto its table.
/// </summary>
public sealed class TrainingSessionConfiguration : AggregateRootTypeConfiguration<TrainingSession, TrainingSessionId>
{
    /// <summary>
    /// The column of <see cref="TrainingOccurrence"/> that names the session it belongs to.
    /// </summary>
    /// <remarks>
    /// A shadow property: an occurrence is reached through its session and never the other way,
    /// so the domain declares no such member and only the store knows the column.
    /// </remarks>
    internal const string OccurrenceForeignKey = "TrainingSessionId";

    /// <summary>
    /// Maps the session's identifiers, its value objects and the occurrences it owns.
    /// </summary>
    protected override void ConfigureAggregate(EntityTypeBuilder<TrainingSession> builder)
    {
        builder.ToTable("TrainingSession");
        builder.HasMany(session => session.LateApprovals)
            .WithOne()
            .HasForeignKey("TrainingSessionId")
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(session => session.LateApprovals).AutoInclude();

        builder.HasMany(session => session.WaitingEntries)
            .WithOne()
            .HasForeignKey("TrainingSessionId")
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(session => session.WaitingEntries).AutoInclude();

        // Two identifiers of things this context does not own, stored as plain values: no foreign
        // key leaves the schema, because the training and its trainer live in the Catalog and one
        // context never reaches into another's tables (ADR 0109, ADR 0114, ADR 0120).
        builder.Property(session => session.TrainingId)
            .HasConversion(id => id.Value, value => TrainingId.Create(value))
            .IsRequired();

        builder.Property(session => session.TrainerId)
            .HasConversion(id => id.Value, value => TrainerId.Create(value))
            .IsRequired();

        // The two questions a fact of another context asks: every session of a training, and every
        // session of a trainer (ADR 0118).
        builder.HasIndex(session => session.TrainingId);
        builder.HasIndex(session => session.TrainerId);

        // Stored as the word the domain uses rather than an ordinal: a column a reader can
        // interpret without a lookup table.
        builder.Property(session => session.Status)
            .HasConversion(status => status.Name, value => TrainingSessionStatus.FromName(value))
            .HasMaxLength(20)
            .IsRequired();

        // A value object made of value objects, so one JSON document rebuilt through the domain's
        // factories, and a null column while a draft has not said how it is delivered (ADR 0115).
        // EF Core never hands a converter a null — a null property is a null column without
        // asking — which is what the two `!` below state.
        builder.Property(session => session.Delivery)
            .HasConversion(delivery => DeliveryDocument.Write(delivery!), json => DeliveryDocument.Read(json));

        // Two moments, so two columns (ADR 0032), and optional as a pair: a draft that has not
        // said when it can be enrolled in has a null in both.
        builder.ComplexProperty(session => session.EnrollmentPeriod, periodBuilder =>
        {
            periodBuilder.IsRequired(false);

            periodBuilder.Property(period => period.OpensAt)
                .HasColumnName("EnrollmentOpensAt")
                .HasPrecision(7);

            periodBuilder.Property(period => period.ClosesAt)
                .HasColumnName("EnrollmentClosesAt")
                .HasPrecision(7);
        });

        builder.ComplexProperty(session => session.MinimumParticipants, minimum =>
        {
            minimum.IsRequired(false);
            minimum.Property(value => value.Count).HasColumnName("MinimumParticipants")
                .HasConversion(count => count,
                    count => StoredValue.Read(MinimumParticipants.Create(count), "MinimumParticipants").Count);
        });

        // Two scalars, so a complex property over two columns (ADR 0032), and optional as a pair:
        // a draft that has not said what a seat costs has a null in both (ADR 0124).
        builder.ComplexProperty(session => session.Price, priceBuilder =>
        {
            priceBuilder.IsRequired(false);

            priceBuilder.Property(price => price.AmountExcludingVat)
                .HasColumnName("PriceExcludingVat")
                .HasPrecision(9, 2);

            priceBuilder.Property(price => price.VatRate)
                .HasColumnName("VatRate");
        });

        builder.ComplexProperty(session => session.Occupancy, occupancyBuilder =>
        {
            occupancyBuilder.Property(occupancy => occupancy.Onsite)
                .HasColumnName("OnsiteSeatsTaken")
                .IsRequired();

            occupancyBuilder.Property(occupancy => occupancy.Remote)
                .HasColumnName("RemoteSeatsTaken")
                .IsRequired();
        });

        builder.Property(session => session.HasEverHadAnEnrollment)
            .HasColumnName("EnrollmentHasBegun")
            .IsRequired();

        builder.Property(session => session.KeptForItsParticipants)
            .IsRequired();

        builder.Property(session => session.FirstScheduleId)
            .HasConversion(id => id.Value, value => FirstScheduleId.Create(value))
            .IsRequired();

        // Read with the status and the close by the worker that settles enrollments, every poll of
        // every host: one index answers the due set without touching a settled row (ADR 0121).
        builder.Property(session => session.EnrollmentSettled)
            .IsRequired();

        builder.HasIndex(session => new { session.Status, session.EnrollmentSettled });

        builder.Property(session => session.PriorityServedAt).HasPrecision(7);

        // Why a session was canceled: a value object made of value objects, so one JSON document
        // (ADR 0115), and a null column while the session is not canceled — or was canceled before
        // cancellations were recorded.
        builder.Property(session => session.Cancellation)
            .HasConversion(cancellation => CancellationDocument.Write(cancellation!), json => CancellationDocument.Read(json));

        // The occurrences called off one by one: values made of value objects, so one JSON document
        // on the session's own row, written through the field behind the read-only view
        // (ADR 0115, ADR 0194). The view itself is mapped, so a projection reads the column alone.
        builder.Property(session => session.CanceledOccurrences)
            .HasField("_canceledOccurrences")
            .HasColumnName("CanceledOccurrences")
            .HasConversion(
                occurrences => CanceledOccurrencesDocument.Write(occurrences),
                json => CanceledOccurrencesDocument.Read(json),
                ValueList.ViewComparer<CanceledOccurrence>())
            .IsRequired();

        // The occurrences are entities of this aggregate, so rows of their own that live and die
        // with the session: removed from it, an occurrence is deleted, and deleting the session
        // deletes them all. Always loaded with it, because every rule about one occurrence needs
        // the others — a session read without them would be an aggregate that cannot decide.
        builder.HasMany(session => session.Replacements).WithOne().HasForeignKey(OccurrenceForeignKey)
            .IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(session => session.Replacements).AutoInclude();

        builder.HasMany(session => session.Occurrences)
            .WithOne()
            .HasForeignKey(OccurrenceForeignKey)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(session => session.Occurrences)
            .AutoInclude();
    }
}
