using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps the feedback survey aggregate onto its table: one row per completed session. Its answers have a table of
/// their own (ADR 0220).
/// </summary>
public sealed class FeedbackSurveyConfiguration : AggregateRootTypeConfiguration<FeedbackSurvey, FeedbackSurveyId>
{
    /// <summary>
    /// The name of the index that holds a session to one survey.
    /// </summary>
    internal const string OneSurveyPerSession = "IX_FeedbackSurvey_OnePerSession";

    /// <summary>
    /// Maps the session and the deadline.
    /// </summary>
    protected override void ConfigureAggregate(EntityTypeBuilder<FeedbackSurvey> builder)
    {
        builder.ToTable("FeedbackSurvey");

        // Named by value, without a foreign key, as an attendance sheet names its session (ADR 0114).
        builder.Property(survey => survey.TrainingSessionId)
            .HasConversion(id => id.Value, value => TrainingSessionId.Create(value))
            .IsRequired();

        builder.Property(survey => survey.ClosesAt).HasPrecision(7).IsRequired();

        builder.HasIndex(survey => survey.TrainingSessionId)
            .HasDatabaseName(OneSurveyPerSession)
            .IsUnique();
    }
}
