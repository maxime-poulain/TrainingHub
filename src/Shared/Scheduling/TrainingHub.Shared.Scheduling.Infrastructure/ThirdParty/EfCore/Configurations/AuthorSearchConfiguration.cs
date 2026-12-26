using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps the searches for the author of a removed comment onto their table (ADR 0222).
/// </summary>
/// <remarks>
/// The removed answer is named without a foreign key: it goes with its author's account, and the record of who searched
/// stays.
/// </remarks>
public sealed class AuthorSearchConfiguration : AggregateRootTypeConfiguration<AuthorSearch, AuthorSearchId>
{
    /// <inheritdoc />
    protected override void ConfigureAggregate(EntityTypeBuilder<AuthorSearch> builder)
    {
        builder.ToTable("AuthorSearch");

        builder.Property(search => search.RemovedAnswerId)
            .HasConversion(id => id.Value, value => RemovedAnswerId.Create(value))
            .IsRequired();
        builder.Property(search => search.RequestedBy)
            .HasConversion(id => id.Value, value => UserId.Create(value))
            .IsRequired();
        builder.Property(search => search.RequestedAt).HasPrecision(7).IsRequired();
        builder.ComplexProperty(search => search.Reason, reason =>
            reason.Property(text => text.Value)
                .HasColumnName("Reason")
                .HasConversion(text => text, text => StoredValue.Read(SearchReason.Create(text), "Reason").Value)
                .HasMaxLength(SearchReason.MaximumLength)
                .IsRequired());

        builder.HasIndex(search => search.RemovedAnswerId);
    }
}
