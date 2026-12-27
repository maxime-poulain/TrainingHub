using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;

/// <summary>
/// Maps the outbox envelope onto its table.
/// </summary>
/// <remarks>
/// A static class rather than an <c>IEntityTypeConfiguration</c>, in the mold of the Identity
/// store's mappings and for the same reason turned around: a context that scans its own assembly
/// for configurations must not find this one by accident. The outbox is shared machinery mapped
/// into whichever context owns the unit of work, and <see cref="OutboxModelBuilderExtensions.ApplyOutbox"/>
/// is the only way in — a call a reader can see, where a scan would have gone quiet the day the
/// context and this mapping stopped sharing an assembly (ADR 0109).
/// </remarks>
public static class OutboxMessageConfiguration
{
    /// <summary>
    /// Maps the envelope columns, and the one index the delivery worker will scan.
    /// </summary>
    /// <remarks>
    /// Every column is declared explicitly, and not out of thoroughness: the envelope's properties
    /// are get-only, and a get-only property EF Core was not told about is silently not a column.
    /// Measured, not assumed — <c>Version</c>, <c>Attempts</c> and <c>Error</c> were missing from
    /// the first draft of this table's migration, with nothing but a smaller file to show for it.
    /// </remarks>
    public static void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("OutboxMessage");

        builder.HasKey(message => message.Id);

        // Minted by the publisher — a version-7 GUID, so key order follows insertion order —
        // never by the database: the id is the delivery ledger's deduplication key, and it has to
        // exist before the row does.
        builder.Property(message => message.Id)
            .ValueGeneratedNever();

        builder.Property(message => message.Name)
            .IsRequired()
            .HasMaxLength(128);

        builder.Property(message => message.Version)
            .IsRequired();

        builder.Property(message => message.Payload)
            .IsRequired();

        // A W3C traceparent is exactly fifty-five characters — two-digit version, dash,
        // thirty-two-digit trace id, dash, sixteen-digit span id, dash, two-digit flags — and
        // the column says so rather than defaulting to max (ADR 0097).
        builder.Property(message => message.TraceParent)
            .HasMaxLength(55);

        builder.Property(message => message.Attempts)
            .IsRequired();

        builder.Property(message => message.Error);

        // The claim is the envelope's concurrency token: every write states the claim it was read
        // under, so a worker whose claim another has replaced writes nothing (ADR 0228). No column
        // of its own, so no migration.
        builder.Property(message => message.ClaimedBy)
            .HasMaxLength(128)
            .IsConcurrencyToken();

        builder.Property(message => message.ClaimedUntil)
            .HasPrecision(7)
            .IsConcurrencyToken();

        // Full precision, declared explicitly rather than left to the default — the same decision
        // the audit columns carry. See ADR 0005.
        builder.Property(message => message.OccurredOnUtc)
            .HasPrecision(7);

        builder.Property(message => message.ProcessedOnUtc)
            .HasPrecision(7);

        builder.Property(message => message.NextAttemptOnUtc)
            .HasPrecision(7);

        builder.Property(message => message.RequeuedOnUtc)
            .HasPrecision(7);

        // Computed from two columns that are mapped, so it is a question rather than a fact and has
        // no column of its own. Said out loud because this configuration declares everything: an
        // unmapped member here is a decision, not a member somebody forgot.
        builder.Ignore(message => message.MayHaveSettledConsumers);

        // The worker's one question — "what is owed, oldest first" — answered by an index that
        // holds only the owed rows: delivered messages fall out of it, so it stays small no matter
        // how much history the table accumulates.
        builder.HasIndex(message => message.OccurredOnUtc)
            .HasFilter("[ProcessedOnUtc] IS NULL")
            .HasDatabaseName("IX_OutboxMessage_Unprocessed");

        // The sweep's mirror question — "what is delivered, oldest first" — so trimming the
        // history past its retention is a range seek that finds nothing almost every poll, which
        // is what makes sweeping on every poll defensible. See ADR 0033.
        builder.HasIndex(message => message.ProcessedOnUtc)
            .HasFilter("[ProcessedOnUtc] IS NOT NULL")
            .HasDatabaseName("IX_OutboxMessage_Delivered");
    }
}
