using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps the report of a comment onto a table of its own, reached only through its answer and deleted with it
/// (ADR 0222).
/// </summary>
public sealed class CommentReportConfiguration : IEntityTypeConfiguration<CommentReport>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CommentReport> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("CommentReport");
        builder.HasKey(report => report.Id);
        builder.Property(report => report.Id)
            .HasConversion(id => id.Value, value => CommentReportId.Create(value))
            .ValueGeneratedNever();
        builder.Property(report => report.CreatedOn).HasPrecision(7);
        builder.Property(report => report.ModifiedOn).HasPrecision(7);

        builder.Property(report => report.Subject)
            .HasConversion(subject => subject.Name, name => ReviewSubject.FromName(name))
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(report => report.Ground)
            .HasConversion(ground => ground.Name, name => ReportGround.FromName(name))
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(report => report.ReportedAt).HasPrecision(7).IsRequired();
        builder.Property(report => report.Status)
            .HasConversion(status => status.Name, name => ReportStatus.FromName(name))
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(report => report.DecidedBy)
            .HasConversion(id => id!.Value, value => UserId.Create(value));
        builder.Property(report => report.DecidedAt).HasPrecision(7);

        // One report at most for each of the two comments, whoever arrives first.
        builder.Property<FeedbackAnswerId>(FeedbackAnswerConfiguration.AnswerForeignKey)
            .HasConversion(id => id.Value, value => FeedbackAnswerId.Create(value));
        builder.HasIndex(FeedbackAnswerConfiguration.AnswerForeignKey, nameof(CommentReport.Subject)).IsUnique();

        // What the administration lists: the reports of one status.
        builder.HasIndex(report => new { report.Status, report.ReportedAt });
    }
}
