using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps an answer to a feedback survey onto its table: one row per enrollment that answered (ADR 0220).
/// </summary>
/// <remarks>
/// The stars are plain columns, without a converter, so that the database can add them up.
/// </remarks>
public sealed class FeedbackAnswerConfiguration : AggregateRootTypeConfiguration<FeedbackAnswer, FeedbackAnswerId>
{
    /// <summary>
    /// The name of the index that holds an enrollment to one answer, whatever two requests do at once.
    /// </summary>
    internal const string OneAnswerPerEnrollment = "IX_FeedbackAnswer_OnePerEnrollment";

    /// <summary>
    /// The name of the shadow property a report is tied to its answer by. The domain declares no such navigation.
    /// </summary>
    internal const string AnswerForeignKey = "FeedbackAnswerId";

    /// <summary>
    /// Maps the session, the enrollment, the author, the two reviews and the reports of their comments.
    /// </summary>
    protected override void ConfigureAggregate(EntityTypeBuilder<FeedbackAnswer> builder)
    {
        builder.ToTable("FeedbackAnswer");

        // All three named by value, without a foreign key, as the survey names its session (ADR 0114).
        builder.Property(answer => answer.TrainingSessionId)
            .HasConversion(id => id.Value, value => TrainingSessionId.Create(value))
            .IsRequired();
        builder.Property(answer => answer.EnrollmentId)
            .HasConversion(id => id.Value, value => EnrollmentId.Create(value))
            .IsRequired();
        builder.Property(answer => answer.Author)
            .HasConversion(id => id.Value, value => UserId.Create(value))
            .IsRequired();

        MapReview(builder, answer => answer.TrainerReview, "Trainer");
        MapReview(builder, answer => answer.TrainingReview, "Training");

        builder.Property(answer => answer.TrainerCommentId)
            .HasConversion(id => id.Value, value => FeedbackCommentId.Create(value))
            .IsRequired();
        builder.Property(answer => answer.TrainingCommentId)
            .HasConversion(id => id.Value, value => FeedbackCommentId.Create(value))
            .IsRequired();

        // Read off the author and the key, and stored nowhere.
        builder.Ignore(answer => answer.AuthorIsForgotten);

        // The answer decides about its reports, so it is never read without them, and they go with it.
        builder.HasMany(answer => answer.Reports)
            .WithOne()
            .HasForeignKey(AnswerForeignKey)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(answer => answer.Reports).AutoInclude();

        builder.HasIndex(answer => answer.EnrollmentId)
            .HasDatabaseName(OneAnswerPerEnrollment)
            .IsUnique();

        // A visitor who reports a comment names it alone.
        builder.HasIndex(answer => answer.TrainerCommentId).IsUnique();
        builder.HasIndex(answer => answer.TrainingCommentId).IsUnique();

        // The averages of a session, and the erasure of an account.
        builder.HasIndex(answer => answer.TrainingSessionId);
        builder.HasIndex(answer => answer.Author);
    }

    private static void MapReview(
        EntityTypeBuilder<FeedbackAnswer> builder, Expression<Func<FeedbackAnswer, SubjectReview?>> review, string subject)
        => builder.ComplexProperty(review, reviewBuilder =>
        {
            reviewBuilder.Property(value => value.Stars).HasColumnName($"{subject}Stars").IsRequired();
            reviewBuilder.Property(value => value.Comment)
                .HasColumnName($"{subject}Comment")
                .HasMaxLength(SubjectReview.LongestComment);
        });
}
