using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps the answers the administration removed onto a table of their own, which no average and no public page reads
/// (ADR 0222).
/// </summary>
public sealed class RemovedAnswerConfiguration : AggregateRootTypeConfiguration<RemovedAnswer, RemovedAnswerId>
{
    /// <summary>
    /// The name of the index that gives each warning of a member a number of its own, whatever two administrators do at
    /// once.
    /// </summary>
    internal const string OneNumberPerWarning = "IX_RemovedAnswer_OneNumberPerWarning";

    /// <inheritdoc />
    protected override void ConfigureAggregate(EntityTypeBuilder<RemovedAnswer> builder)
    {
        builder.ToTable("RemovedAnswer");

        // Named by value, without a foreign key, as the answer named them (ADR 0114).
        builder.Property(removed => removed.TrainingSessionId)
            .HasConversion(id => id!.Value, value => TrainingSessionId.Create(value));
        builder.Property(removed => removed.EnrollmentId)
            .HasConversion(id => id!.Value, value => EnrollmentId.Create(value));
        builder.Property(removed => removed.Author)
            .HasConversion(id => id!.Value, value => UserId.Create(value));

        MapReview(builder, removed => removed.TrainerReview, "Trainer");
        MapReview(builder, removed => removed.TrainingReview, "Training");

        builder.Property(removed => removed.Subject)
            .HasConversion(subject => subject.Name, name => ReviewSubject.FromName(name))
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(removed => removed.Ground)
            .HasConversion(ground => ground.Name, name => ReportGround.FromName(name))
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(removed => removed.ReportedAt).HasPrecision(7).IsRequired();
        builder.Property(removed => removed.RemovedBy)
            .HasConversion(id => id.Value, value => UserId.Create(value))
            .IsRequired();
        builder.Property(removed => removed.RemovedAt).HasPrecision(7).IsRequired();

        builder.HasIndex(removed => new { removed.Author, removed.WarningNumber })
            .HasDatabaseName(OneNumberPerWarning)
            .IsUnique();
        builder.HasIndex(removed => removed.EnrollmentId).IsUnique();
        builder.HasIndex(removed => removed.RemovedAt);
    }

    private static void MapReview(
        EntityTypeBuilder<RemovedAnswer> builder, Expression<Func<RemovedAnswer, SubjectReview?>> review, string subject)
        => builder.ComplexProperty(review, reviewBuilder =>
        {
            reviewBuilder.Property(value => value.Stars).HasColumnName($"{subject}Stars").IsRequired();
            reviewBuilder.Property(value => value.Comment)
                .HasColumnName($"{subject}Comment")
                .HasMaxLength(SubjectReview.LongestComment);
        });
}
