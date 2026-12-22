using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The <c>Outcome</c> column: what became of an occurrence, written as one JSON document and rebuilt
/// through the domain's factories.
/// </summary>
/// <remarks>
/// A value object made of value objects — a kind, an instant, an optional cause, an optional note —
/// so the document holds plain parts (ADR 0115), and a null column while nobody has said.
/// </remarks>
internal static class OccurrenceOutcomeDocument
{
    private const string Column = "Outcome";

    /// <summary>
    /// Writes an outcome as the document its column holds.
    /// </summary>
    public static string Write(OccurrenceOutcome outcome)
        => StoredDocument.Write(new StoredOutcome(outcome.Kind, outcome.RecordedAt, outcome.Cause?.Name, outcome.Note?.Value,
            [.. outcome.TeachingRecords.Select(record => new StoredTeachingRecord(
                record.Minutes, record.AuthorId.Value, record.RecordedAt, record.Reason?.Text))]));

    /// <summary>
    /// Rebuilds an outcome from the document its column holds.
    /// </summary>
    public static OccurrenceOutcome Read(string json)
    {
        var stored = StoredDocument.Read<StoredOutcome>(json, Column);

        return StoredValue.Read(
            OccurrenceOutcome.Create(
                stored.Kind,
                stored.RecordedAt,
                stored.Cause is null ? null : NotGivenCause.FromName(stored.Cause),
                stored.Note is null ? null : StoredValue.Read(CancellationNote.Create(stored.Note), Column),
                stored.TeachingRecords?.ConvertAll(ReadTeachingRecord)),
            Column);
    }

    private static TeachingRecord ReadTeachingRecord(StoredTeachingRecord record)
        => StoredValue.Read(TeachingRecord.Create(
            StoredValue.Read(TaughtMinutes.Create(record.Minutes), Column), UserId.Create(record.AuthorId), record.RecordedAt,
            record.Reason is null ? null : StoredValue.Read(AttendanceCorrectionReason.Create(record.Reason), Column)), Column);

    // Older outcomes have no teaching declarations. Reading them must not invent one.
    private sealed record StoredOutcome(string Kind, DateTimeOffset RecordedAt, string? Cause, string? Note,
        List<StoredTeachingRecord>? TeachingRecords = null);

    private sealed record StoredTeachingRecord(int Minutes, Guid AuthorId, DateTimeOffset RecordedAt, string? Reason);
}
