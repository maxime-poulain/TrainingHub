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

    /// <summary>
    /// The aggregate's private field the occurrences its participant declined are stored through.
    /// </summary>
    internal const string DeclinedOccurrencesField = "_declinedOccurrences";

    /// <summary>
    /// The aggregate's private field its participant's breaks are stored through.
    /// </summary>
    internal const string ParticipationBreaksField = "_participationBreaks";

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

        // Each break lists the occurrences it covers, a list inside a list: one document, rebuilt
        // through its factory (ADR 0115, ADR 0199).
        builder.Ignore(enrollment => enrollment.ParticipationBreaks);
        builder.Property<List<ParticipationBreak>>(ParticipationBreaksField)
            .HasColumnName("ParticipationBreaks")
            .HasConversion(breaks => ParticipationBreaksDocument.Write(breaks),
                json => ParticipationBreaksDocument.Read(json), ValueList.Comparer<ParticipationBreak>())
            .IsRequired();

        // Preserve the order and seat names used to determine the effective seat (ADR 0142).
        builder.Ignore(enrollment => enrollment.SeatChanges);
        builder.ComplexCollection<List<OccurrenceSeatChange>, OccurrenceSeatChange>(SeatChangesField, changes =>
        {
            changes.ToJson("SeatChanges");
            changes.Property(change => change.TrainingOccurrenceId)
                .HasConversion(id => id.Value, id => TrainingOccurrenceId.Create(id));
            changes.Property(change => change.PreviousSeat).HasConversion(seat => seat.Name, name => DeliveryChoice.FromName(name));
            changes.Property(change => change.NewSeat).HasConversion(seat => seat.Name, name => DeliveryChoice.FromName(name));
            changes.Property(change => change.ChangedAt).Metadata.SetPrecision(7);
        });

        // One line per occurrence declined, read beside the seats it takes away (ADR 0196).
        builder.Ignore(enrollment => enrollment.DeclinedOccurrences);
        builder.ComplexCollection<List<DeclinedOccurrence>, DeclinedOccurrence>(DeclinedOccurrencesField, declined =>
        {
            declined.ToJson("DeclinedOccurrences");
            declined.Property(item => item.TrainingOccurrenceId)
                .HasConversion(id => id.Value, id => TrainingOccurrenceId.Create(id));
            declined.Property(item => item.DeclinedStart).Metadata.SetPrecision(7);
            declined.Property(item => item.DeclinedAt).Metadata.SetPrecision(7);
        });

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

        // The verdicts alone are stored, and the amount stays the agreed price (ADR 0227).
        builder.Property(enrollment => enrollment.WithdrawnWithRefund).IsRequired();
        builder.Property(enrollment => enrollment.RefundLostByTransfer).IsRequired();
        builder.Ignore(enrollment => enrollment.WithdrawalRefundDue);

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

        // Empty on every enrollment that no longer needs one: deleting the request leaves no trace (ADR 0202).
        builder.Property(enrollment => enrollment.AccommodationRequest)
            .HasConversion(request => AccommodationRequestDocument.Write(request!),
                json => AccommodationRequestDocument.Read(json));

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

        builder.ComplexProperty(enrollment => enrollment.AgreedTitle, title =>
        {
            title.IsRequired(false);
            title.Property(value => value.Value).HasColumnName("AgreedTitle")
                .HasMaxLength(AgreedTitle.MaximumLength)
                .HasConversion(text => text,
                    text => StoredValue.Read(AgreedTitle.Create(text), "AgreedTitle").Value)
                .IsRequired();
        });

        // What was confirmed and when, together or not at all (ADR 0203).
        builder.ComplexProperty(enrollment => enrollment.PrerequisitesDeclaration, declaration =>
        {
            declaration.IsRequired(false);
            declaration.Property(value => value.Text).HasColumnName("ConfirmedPrerequisites")
                .HasMaxLength(StatedPrerequisites.MaximumLength)
                .HasConversion(text => text,
                    text => StoredValue.Read(StatedPrerequisites.Create(text), "ConfirmedPrerequisites").Text)
                .IsRequired();
            declaration.Property(value => value.DeclaredAt).HasColumnName("PrerequisitesConfirmedAt")
                .HasPrecision(7);
        });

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
