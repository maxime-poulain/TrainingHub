using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps the attendance sheet aggregate onto its table.
/// </summary>
public sealed class AttendanceSheetConfiguration : AggregateRootTypeConfiguration<AttendanceSheet, AttendanceSheetId>
{
    /// <summary>
    /// The name of the index that holds an occurrence to one sheet.
    /// </summary>
    internal const string OneSheetPerOccurrence = "IX_AttendanceSheet_OnePerOccurrence";

    /// <summary>
    /// The aggregate's private field its lines are stored through.
    /// </summary>
    internal const string EntriesField = "_entries";

    /// <summary>The field containing requests and decisions.</summary>
    internal const string ReviewsField = "_reviews";

    /// <summary>The field containing the ordered evaluation revisions.</summary>
    internal const string EvaluationsField = "_evaluations";

    /// <summary>
    /// Maps the sheet's identifiers, its occurrence, its lines and its outcome.
    /// </summary>
    protected override void ConfigureAggregate(EntityTypeBuilder<AttendanceSheet> builder)
    {
        builder.ToTable("AttendanceSheet");

        // The session, its occurrence and its trainer are this context's own, and no foreign key is
        // drawn to them: a sheet outlives nothing of the session's, and the occurrence's identifier
        // is the one the trainer's calendar and a reschedule already name (ADR 0114, ADR 0120).
        builder.Property(sheet => sheet.TrainingSessionId)
            .HasConversion(id => id.Value, value => TrainingSessionId.Create(value))
            .IsRequired();

        builder.Property(sheet => sheet.TrainingOccurrenceId)
            .HasConversion(id => id.Value, value => TrainingOccurrenceId.Create(value))
            .IsRequired();

        builder.Property(sheet => sheet.TrainerId)
            .HasConversion(id => id.Value, value => TrainerId.Create(value))
            .IsRequired();

        // Two moments, so two columns a query can order and compare (ADR 0032). Named for the occurrence
        // they describe, so they cannot be mistaken for the sheet's own audit instants.
        builder.ComplexProperty(sheet => sheet.Schedule, scheduleBuilder =>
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

        // A collection of values made of value objects: one JSON document on the sheet's own row,
        // rebuilt through the domain's factories (ADR 0107, ADR 0115). Mapped on the field, because
        // the aggregate exposes a read-only view of it.
        builder.Ignore(sheet => sheet.RecordingClosesAt);
        builder.Ignore(sheet => sheet.EvaluationDeadline);
        builder.Ignore(sheet => sheet.Evaluations);
        builder.Property<List<OccurrenceEvaluation>>(EvaluationsField)
            .HasColumnName("Evaluations")
            .HasConversion(
                evaluations => EvaluationsDocument.Write(evaluations),
                json => EvaluationsDocument.Read(json),
                ValueList.Comparer<OccurrenceEvaluation>())
            .IsRequired();

        builder.Ignore(sheet => sheet.Reviews);
        builder.Property<List<AttendanceReview>>(ReviewsField)
            .HasColumnName("Reviews")
            .HasConversion(
                reviews => ReviewsDocument.Write(reviews),
                json => ReviewsDocument.Read(json),
                ValueList.Comparer<AttendanceReview>())
            .IsRequired();

        builder.Ignore(sheet => sheet.Entries);
        builder.Property<List<AttendanceEntry>>(EntriesField)
            .HasColumnName("Entries")
            .HasConversion(
                entries => AttendanceEntriesDocument.Write(entries),
                json => AttendanceEntriesDocument.Read(json),
                ValueList.Comparer<AttendanceEntry>())
            .IsRequired();

        // A value object made of value objects, so one JSON document, and a null column while
        // nobody has said what became of the occurrence (ADR 0115). EF Core never hands a converter a
        // null, which is what the `!` states.
        builder.Property(sheet => sheet.Outcome)
            .HasConversion(outcome => OccurrenceOutcomeDocument.Write(outcome!), json => OccurrenceOutcomeDocument.Read(json));

        // One sheet per occurrence. The use case asks first; this is what settles two requests
        // racing past the question.
        builder.HasIndex(sheet => sheet.TrainingOccurrenceId)
            .HasDatabaseName(OneSheetPerOccurrence)
            .IsUnique();

        // A session's sheets, which the cancellation, the settlement and the completion read by
        // their session. The worker's other question, the open sheets by the time they ended, scans
        // a table that keeps one row per occurrence held, and gains no index until it shows in a plan.
        builder.HasIndex(sheet => sheet.TrainingSessionId);
    }
}
