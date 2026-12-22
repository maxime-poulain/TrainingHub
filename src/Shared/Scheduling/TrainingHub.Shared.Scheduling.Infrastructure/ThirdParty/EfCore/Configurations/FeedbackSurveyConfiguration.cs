using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps the feedback survey aggregate onto its table: one row per completed session, and none per answer (ADR 0204).
/// </summary>
public sealed class FeedbackSurveyConfiguration : AggregateRootTypeConfiguration<FeedbackSurvey, FeedbackSurveyId>
{
    /// <summary>
    /// The name of the index that holds a session to one survey.
    /// </summary>
    internal const string OneSurveyPerSession = "IX_FeedbackSurvey_OnePerSession";

    /// <summary>
    /// Maps the session, the deadline, the tally and the receipts.
    /// </summary>
    protected override void ConfigureAggregate(EntityTypeBuilder<FeedbackSurvey> builder)
    {
        builder.ToTable("FeedbackSurvey");

        // Named by value, without a foreign key, as an attendance sheet names its session (ADR 0114).
        builder.Property(survey => survey.TrainingSessionId)
            .HasConversion(id => id.Value, value => TrainingSessionId.Create(value))
            .IsRequired();

        builder.Property(survey => survey.ClosesAt).HasPrecision(7).IsRequired();

        // Totals and nothing they could be taken apart into: no answer has a row, a key or an instant.
        builder.ComplexProperty(survey => survey.Tally, tallyBuilder =>
        {
            tallyBuilder.Property(tally => tally.AnswerCount).HasColumnName("AnswerCount").IsRequired();
            tallyBuilder.Property(tally => tally.ContentPoints).HasColumnName("ContentPoints").IsRequired();
            tallyBuilder.Property(tally => tally.TrainerPoints).HasColumnName("TrainerPoints").IsRequired();
            tallyBuilder.Property(tally => tally.OrganizationPoints).HasColumnName("OrganizationPoints").IsRequired();
            tallyBuilder.Property(tally => tally.RecommendationPoints).HasColumnName("RecommendationPoints").IsRequired();
        });

        // Who has answered, on the root's own row, so its version settles two answers sent at once.
        builder.Property(survey => survey.Receipts)
            .HasConversion(receipts => AnswerReceiptsDocument.Write(receipts), json => AnswerReceiptsDocument.Read(json))
            .IsRequired();

        builder.HasIndex(survey => survey.TrainingSessionId)
            .HasDatabaseName(OneSurveyPerSession)
            .IsUnique();
    }
}
