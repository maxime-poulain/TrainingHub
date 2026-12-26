using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;

namespace TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps the training aggregate onto its table.
/// </summary>
public sealed class TrainingConfiguration : AggregateRootTypeConfiguration<Training, TrainingId>
{
    /// <summary>
    /// The aggregate's private field the topics are stored through.
    /// </summary>
    /// <remarks>
    /// One spelling for the mapping and for every reader that projects the topics with
    /// <c>EF.Property</c>. A renamed field fails the model at its first build, naming this one.
    /// </remarks>
    internal const string TopicsField = "_topics";

    /// <summary>
    /// Maps the detail value objects, the topics and the per-trainer unique title.
    /// </summary>
    protected override void ConfigureAggregate(EntityTypeBuilder<Training> builder)
    {
        builder.ToTable("Training");

        builder.Property(training => training.TrainerId)
            .HasConversion(
                id => id.Value,
                value => TrainerId.Create(value));

        // A complex property of one member, where ADR 0032 says a single scalar converts — the one
        // exception that record now carries, and ADR 0060 is why. A converted column is one EF Core
        // compares for equality without being able to look inside: `Title.Value.Contains(term)`
        // answers "could not be translated" on a conversion and translates on this. The whole
        // administrative search rests on that one difference.
        //
        // The column and the rule agree at a hundred characters. They did not always: the column was
        // deliberately made roomier than TrainingTitle enforced, so that tightening or relaxing that
        // rule cost no schema change — slack that absorbed the move from thirty to fifty without a
        // migration. Raising the rule to meet the column spent it.
        builder.ComplexProperty(training => training.Title, titleBuilder =>
        {
            titleBuilder.Property(title => title.Value)
                .HasColumnName("Title")
                .HasMaxLength(100)
                .IsRequired();
        });

        // The three texts are nullable because a draft may say none of them yet. That a published
        // training has all three is the aggregate's rule: the withheld training a draft became may
        // lack them too, and the status alone decides (ADR 0226).
        builder.Property(training => training.Description)
            .HasConversion(
                description => description!.Value,
                value => StoredValue.Read(TrainingDescription.Create(value), "Description"))
            .HasMaxLength(500);

        builder.Property(training => training.Prerequisites)
            .HasConversion(
                prerequisites => prerequisites!.Value,
                value => StoredValue.Read(TrainingPrerequisites.Create(value), "Prerequisites"))
            .HasMaxLength(500);

        builder.Property(training => training.AcquiredSkills)
            .HasConversion(
                acquiredSkills => acquiredSkills!.Value,
                value => StoredValue.Read(AcquiredSkills.Create(value), "AcquiredSkills"))
            .HasMaxLength(500);

        // Two columns flattened on the training's row, and optional: a trainer who suggests no price
        // leaves both null. Amount and rate are null together because the aggregate only ever sets
        // the value object whole; the amount including VAT is computed and has no column (ADR 0125).
        builder.ComplexProperty(training => training.IndicativePrice, priceBuilder =>
        {
            priceBuilder.IsRequired(false);

            priceBuilder.Property(price => price.AmountExcludingVat)
                .HasColumnName("IndicativePriceExcludingVat")
                .HasPrecision(9, 2);

            priceBuilder.Property(price => price.VatRate)
                .HasColumnName("IndicativeVatRate");
        });

        // One column holding one word: a status is a single value of a closed set. Persisted
        // as the word the domain uses rather than an ordinal — a column a human can read, and one
        // that cannot silently change meaning when a value is inserted into the middle of the set.
        builder.Property(training => training.Status)
            .HasConversion(
                status => status.Name,
                value => TrainingStatus.FromName(value))
            .HasMaxLength(20)
            .IsRequired();

        // Null for as long as the training was never on offer, and written once after that. The
        // offset is always zero, since the instant comes from the application's clock in UTC.
        builder.Property(training => training.FirstPublishedOn)
            .HasPrecision(7);

        // Flattened beside the status it belongs to, and optional: a training nobody withheld has a
        // null here. The pair carries an invariant the database cannot state — the reason is present
        // if and only if the status is Withheld — which the aggregate holds instead, since it is the
        // only writer of either (ADR 0052).
        builder.ComplexProperty(training => training.WithholdingReason, reasonBuilder =>
        {
            reasonBuilder.IsRequired(false);
            reasonBuilder.Property(reason => reason.Value)
                .HasColumnName("WithholdingReason")
                .HasMaxLength(WithholdingReason.MaximumLength);
        });

        // A collection of values, stored as one: a JSON column on the training's own row, read
        // back through a complex collection that gives a topic no key and no tracked identity.
        // It used to be an owned entity in a TrainingTopic side table, and an owned entity is an
        // identity: the domain files every training under the same sixteen Topic instances, so
        // two trainings saved together naming one topic handed it to the second and silently
        // dropped it from the first (ADR 0107).
        //
        // Mapped on the field rather than on Topics, because the aggregate exposes a read-only
        // view and EF Core 11 sets a complex collection only through an IList<T>. The domain keeps
        // its encapsulation; this configuration and every query that projects the topics name the
        // field instead, through TopicsField — StoredTopics rewrites the application's own
        // projection to do the same.
        builder.Ignore(training => training.Topics);
        builder.ComplexCollection<List<Topic>, Topic>(TopicsField, topicsBuilder =>
        {
            topicsBuilder.ToJson("Topics");
            topicsBuilder.Property(topic => topic.Name)
                .IsRequired();
        });

        // The business rule "a trainer cannot have two trainings with the same title" is checked
        // upfront by IUniquenessTitleChecker for fast feedback, and only a unique index makes it
        // hold under concurrency (check-then-act race): UnitOfWork turns SQL error 2601 or 2627
        // into Training.DuplicateTitle, and the caller gets the same 409 either way.
        //
        // Declared through the complex property, member and all. EF Core 10 could not index a
        // scalar nested in a complex type, so for a while the model left this index to the
        // migration that created it (ADR 0060); EF Core 11 can, and the model describes what the
        // database enforces again (ADR 0099).
        builder.HasIndex(training => new { training.TrainerId, training.Title.Value })
            .IsUnique();
    }
}
