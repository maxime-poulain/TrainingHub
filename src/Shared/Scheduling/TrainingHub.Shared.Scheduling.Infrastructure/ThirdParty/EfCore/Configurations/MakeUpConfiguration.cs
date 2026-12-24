using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Maps a make-up onto its table (ADR 0200).
/// </summary>
/// <remarks>
/// It names an enrollment, sessions and classes, never an account, so unlinking an enrollment from its
/// member leaves nothing personal here (ADR 0184). As elsewhere in this schema, no foreign key is drawn.
/// </remarks>
public sealed class MakeUpConfiguration : AggregateRootTypeConfiguration<MakeUp, MakeUpId>
{
    /// <summary>The name of the index that holds an absence to one open make-up.</summary>
    internal const string OneOpenPerAbsence = "IX_MakeUp_OneOpenPerAbsence";

    /// <inheritdoc />
    protected override void ConfigureAggregate(EntityTypeBuilder<MakeUp> builder)
    {
        builder.ToTable("MakeUp");
        builder.Ignore(makeUp => makeUp.ClosesAt);

        builder.Property(makeUp => makeUp.EnrollmentId)
            .HasConversion(id => id.Value, value => EnrollmentId.Create(value))
            .IsRequired();
        builder.Property(makeUp => makeUp.TrainingId)
            .HasConversion(id => id.Value, value => TrainingId.Create(value))
            .IsRequired();
        builder.Property(makeUp => makeUp.MissedSessionId)
            .HasConversion(id => id.Value, value => TrainingSessionId.Create(value))
            .IsRequired();
        builder.Property(makeUp => makeUp.MissedOccurrenceId)
            .HasConversion(id => id.Value, value => TrainingOccurrenceId.Create(value))
            .IsRequired();
        builder.Property(makeUp => makeUp.MissedStart).HasPrecision(7).IsRequired();

        builder.Property(makeUp => makeUp.Status)
            .HasConversion(status => status.Name, value => MakeUpStatus.FromName(value))
            .HasMaxLength(20)
            .IsRequired();

        // The class wished for, designated or lost, which a sheet, a calendar and a reminder look for by
        // its session and its occurrence.
        builder.ComplexProperty(makeUp => makeUp.Host, host =>
        {
            host.IsRequired(false);
            host.Property(day => day!.TrainingSessionId)
                .HasColumnName("HostSessionId")
                .HasConversion(id => id.Value, value => TrainingSessionId.Create(value))
                .IsRequired();
            host.Property(day => day!.TrainingOccurrenceId)
                .HasColumnName("HostOccurrenceId")
                .HasConversion(id => id.Value, value => TrainingOccurrenceId.Create(value))
                .IsRequired();
            host.Property(day => day!.StartsAt)
                .HasColumnName("HostStartsAt")
                .HasPrecision(7)
                .IsRequired();
        });

        builder.Property(makeUp => makeUp.Seat)
            .HasConversion(seat => seat!.Name, value => DeliveryChoice.FromName(value))
            .HasMaxLength(10);

        builder.Property(makeUp => makeUp.SpentProposals)
            .HasConversion(spent => spent.Count, count => StoredValue.Read(SpentProposals.Create(count), "ProposalsSpent"))
            .HasColumnName("ProposalsSpent")
            .IsRequired();

        builder.Property(makeUp => makeUp.RequestedAt).HasPrecision(7).IsRequired();
        builder.Property(makeUp => makeUp.ConfirmBy).HasPrecision(7);
        builder.Property(makeUp => makeUp.MovedAt).HasPrecision(7);
        builder.Property(makeUp => makeUp.BookedAt).HasPrecision(7);
        builder.Property(makeUp => makeUp.PlaceLostAt).HasPrecision(7);
        builder.Property(makeUp => makeUp.ReopenedAt).HasPrecision(7);
        builder.Property(makeUp => makeUp.EndedAt).HasPrecision(7);

        // The use case reads first. This settles two requests that read together.
        builder.HasIndex(makeUp => new { makeUp.EnrollmentId, makeUp.MissedOccurrenceId })
            .IsUnique()
            .HasFilter($"[Status] IN ('{MakeUpStatus.Requested.Name}', '{MakeUpStatus.Proposed.Name}', '{MakeUpStatus.Booked.Name}')")
            .HasDatabaseName(OneOpenPerAbsence);
        builder.HasIndex(makeUp => new { makeUp.TrainingId, makeUp.Status });
    }
}
