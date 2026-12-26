using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps what counts against a member who answers surveys onto one row of their own (ADR 0225).
/// </summary>
/// <remarks>
/// The warnings stay on the versioned row, so of two removals that read the same warnings only one is saved. No question
/// looks inside them: a row is found by its member.
/// </remarks>
public sealed class FeedbackRightConfiguration : AggregateRootTypeConfiguration<FeedbackRight, UserId>
{
    /// <summary>The aggregate's private field its warnings are stored through.</summary>
    internal const string WarningsField = "_warnings";

    /// <summary>The aggregate's private field the end of a suspension is stored through.</summary>
    internal const string SuspendedUntilField = "_suspendedUntil";

    /// <remarks>
    /// The row is created and changed at the instants of removals. A stamp would lead from a removed answer that forgot its
    /// author to the member, after the warning itself is erased (ADR 0225).
    /// </remarks>
    /// <inheritdoc />
    protected override bool KeepsAuditStamps => false;

    /// <inheritdoc />
    protected override void ConfigureAggregate(EntityTypeBuilder<FeedbackRight> builder)
    {
        builder.ToTable("FeedbackRight");

        // There is one row per warned member because the primary key is the member.
        builder.Property(right => right.Id).HasColumnName("MemberId");

        builder.ComplexCollection<List<Warning>, Warning>(WarningsField, warnings =>
        {
            warnings.ToJson("Warnings");
            warnings.Property(warning => warning.Ground)
                .HasConversion(ground => ground.Name, name => ReportGround.FromName(name))
                .IsRequired();
            warnings.Property(warning => warning.DecidedAt).Metadata.SetPrecision(7);
            warnings.Ignore(warning => warning.EndsAt);
        });
        builder.Property<DateTimeOffset?>(SuspendedUntilField)
            .HasColumnName("SuspendedUntil")
            .HasPrecision(7);
    }
}
