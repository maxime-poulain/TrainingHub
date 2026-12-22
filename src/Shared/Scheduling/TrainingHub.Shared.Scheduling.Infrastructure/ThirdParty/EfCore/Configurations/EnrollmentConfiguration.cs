using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps the enrollment aggregate onto its table.
/// </summary>
public sealed class EnrollmentConfiguration : AggregateRootTypeConfiguration<Enrollment, EnrollmentId>
{
    /// <summary>
    /// The name of the index that holds a member to one seat per session.
    /// </summary>
    internal const string OneActiveEnrollmentPerParticipant = "IX_Enrollment_OneActivePerParticipant";

    /// <summary>
    /// The aggregate's private field its changes of seat are stored through.
    /// </summary>
    internal const string SeatChangesField = "_seatChanges";

    /// <summary>Declarations stored on each enrollment.</summary>
    internal const string AbsenceReportsField = "_absenceReports";

    /// <summary>The reprimand history stored as a single document.</summary>
    public const string ReprimandsField = "_reprimands";

    /// <summary>The administrative correction history.</summary>
    internal const string CorrectionsField = "_correctedExclusions";

    /// <summary>
    /// Maps the enrollment's identifiers, its seat, the changes of it, its agreed price and its life.
    /// </summary>
    protected override void ConfigureAggregate(EntityTypeBuilder<Enrollment> builder)
    {
        builder.ToTable("Enrollment");

        builder.Property(enrollment => enrollment.IncomingTransferId)
            .HasConversion(id => id!.Value, value => EnrollmentTransferId.Create(value));

        builder.Property(enrollment => enrollment.OutgoingTransferId)
            .HasConversion(id => id!.Value, value => EnrollmentTransferId.Create(value));

        // The session is this context's own, but no foreign key is drawn to it: an enrollment
        // outlives nothing of the session's, and the two aggregates are kept in step by the domain
        // service rather than by a cascade (ADR 0127). The account lives in Identity, a store this
        // schema never points into (ADR 0114).
        builder.Property(enrollment => enrollment.TrainingSessionId)
            .HasConversion(id => id.Value, value => TrainingSessionId.Create(value))
            .IsRequired();

        builder.Property(enrollment => enrollment.InvitedScheduleId)
            .HasConversion(id => id!.Value, value => FirstScheduleId.Create(value));
        builder.Property(enrollment => enrollment.ReconfirmedScheduleId)
            .HasConversion(id => id!.Value, value => FirstScheduleId.Create(value));

        builder.Property(enrollment => enrollment.Participant)
            .HasConversion(id => id.Value, value => UserId.Create(value))
            .IsRequired();

        builder.Property(enrollment => enrollment.Seat)
            .HasConversion(seat => seat.Name, value => DeliveryChoice.FromName(value))
            .HasMaxLength(10)
            .IsRequired();

        builder.Ignore(enrollment => enrollment.AbsenceReports);
        builder.Property<List<AbsenceReport>>(AbsenceReportsField)
            .HasColumnName("AbsenceReports")
            .HasConversion(reports => AbsenceReportsDocument.Write(reports),
                json => AbsenceReportsDocument.Read(json), ValueList.Comparer<AbsenceReport>())
            .IsRequired();

        // A collection of values made of value objects: one JSON document on the enrollment's own
        // row, rebuilt through the domain's factory (ADR 0107, ADR 0115). Mapped on the field,
        // because the aggregate exposes a read-only view of it. It is both the history of the
        // changes and what the seat held for an occurrence is read from (ADR 0142).
        builder.Ignore(enrollment => enrollment.SeatChanges);
        builder.Property<List<OccurrenceSeatChange>>(SeatChangesField)
            .HasColumnName("SeatChanges")
            .HasConversion(
                changes => SeatChangesDocument.Write(changes),
                json => SeatChangesDocument.Read(json),
                ValueList.Comparer<OccurrenceSeatChange>())
            .IsRequired();

        builder.Property(enrollment => enrollment.Status)
            .HasConversion(status => status.Name, value => EnrollmentStatus.FromName(value))
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(enrollment => enrollment.EnrolledAt)
            .HasPrecision(7)
            .IsRequired();

        builder.Property(enrollment => enrollment.LeftAt).HasPrecision(7);

        builder.Property(enrollment => enrollment.WithdrawnAt)
            .HasPrecision(7);

        builder.Property(enrollment => enrollment.CanceledAt)
            .HasPrecision(7);

        builder.Property(enrollment => enrollment.RefusedAt)
            .HasPrecision(7);

        builder.ComplexProperty(enrollment => enrollment.RefusalMotive, motiveBuilder =>
        {
            motiveBuilder.IsRequired(false);

            motiveBuilder.Property(motive => motive.Name)
                .HasColumnName("RefusalMotive")
                .HasMaxLength(32)
                .IsRequired();

            motiveBuilder.Property(motive => motive.Explanation)
                .HasColumnName("RefusalExplanation")
                .HasMaxLength(ConductMotive.MaximumExplanationLength);
        });

        builder.Ignore(enrollment => enrollment.RefusalRefundDue);

        builder.Property(enrollment => enrollment.ExcludedAt).HasPrecision(7);
        builder.Property(enrollment => enrollment.ExcludedBy)
            .HasConversion(id => id!.Value, value => UserId.Create(value));

        builder.ComplexProperty(enrollment => enrollment.ExclusionMotive, motive =>
        {
            motive.IsRequired(false);
            motive.Property(item => item.Code).HasColumnName("ExclusionMotive").HasMaxLength(32).IsRequired();
            motive.Property(item => item.Explanation).HasColumnName("ExclusionExplanation");
            motive.Ignore(item => item.PermitsImmediateExclusion);
        });

        builder.Property(enrollment => enrollment.ExclusionDocument)
            .HasConversion(document => DisciplineDocuments.WriteDocument(document!),
                json => DisciplineDocuments.ReadDocument(json));

        builder.Ignore(enrollment => enrollment.Reprimands);
        builder.Property<List<Reprimand>>(ReprimandsField)
            .HasColumnName("Reprimands")
            .HasConversion(items => DisciplineDocuments.WriteReprimands(items),
                json => DisciplineDocuments.ReadReprimands(json), ValueList.Comparer<Reprimand>())
            .IsRequired();

        builder.Ignore(enrollment => enrollment.CorrectedExclusions);
        builder.Property<List<CorrectedExclusion>>(CorrectionsField)
            .HasColumnName("CorrectedExclusions")
            .HasConversion(items => DisciplineDocuments.WriteCorrections(items),
                json => DisciplineDocuments.ReadCorrections(json), ValueList.Comparer<CorrectedExclusion>())
            .IsRequired();

        // Two scalars, so a complex property, required: an enrollment always agreed to a price
        // (ADR 0124). The amount including VAT is computed and has no column.
        builder.ComplexProperty(enrollment => enrollment.AgreedPrice, priceBuilder =>
        {
            priceBuilder.Property(price => price.AmountExcludingVat)
                .HasColumnName("AgreedPriceExcludingVat")
                .HasPrecision(9, 2);

            priceBuilder.Property(price => price.VatRate)
                .HasColumnName("AgreedVatRate");
        });

        // One text, so one converted column (ADR 0032), read back through the factory: a null on an
        // enrollment taken before titles were kept, or whose training the Catalog could not name
        // (ADR 0185). Nothing searches it, so it needs no complex property (ADR 0060).
        builder.Property(enrollment => enrollment.AgreedTitle)
            .HasConversion(
                title => title!.Value,
                value => StoredValue.Read(AgreedTitle.Create(value), "AgreedTitle"))
            .HasMaxLength(AgreedTitle.MaximumLength);

        // One seat per member and session among the enrollments that hold one. The use case asks
        // first; this is what settles two requests racing past the question (ADR 0127).
        builder.HasIndex(enrollment => new { enrollment.TrainingSessionId, enrollment.Participant })
            .HasDatabaseName(OneActiveEnrollmentPerParticipant)
            .IsUnique()
            .HasFilter($"[Status] = '{EnrollmentStatus.Confirmed.Name}'");

        // The member's own list, read by participant whatever became of each enrollment, which the
        // filtered index above does not hold.
        builder.HasIndex(enrollment => enrollment.Participant);
    }
}
