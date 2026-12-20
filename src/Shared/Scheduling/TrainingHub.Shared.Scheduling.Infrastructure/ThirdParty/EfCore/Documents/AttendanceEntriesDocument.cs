using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The <c>Entries</c> column: the lines of an attendance sheet, written as one JSON document and
/// rebuilt through the domain's factories.
/// </summary>
/// <remarks>
/// A collection of values made of value objects — an enrollment, a seat, a mark — so the document
/// holds plain parts and each line comes back through its factory (ADR 0115).
/// </remarks>
internal static class AttendanceEntriesDocument
{
    private const string Column = "Entries";

    /// <summary>
    /// Writes the lines of a sheet as the document its column holds.
    /// </summary>
    public static string Write(List<AttendanceEntry> entries)
        => StoredDocument.Write(entries.ConvertAll(entry => new StoredEntry(
            entry.EnrollmentId.Value,
            entry.Seat.Name,
            entry.Mark.Name,
            [.. entry.Corrections.Select(change => new StoredCorrection(
                change.PreviousMark.Name, change.NewMark.Name, change.Author.Value, change.CorrectedAt,
                change.IsAdministrative, change.Reason?.Text))],
            [.. entry.Observations.Select(note => new StoredObservation(note.Text, note.RecordedAt))])));

    /// <summary>
    /// Rebuilds the lines of a sheet from its document.
    /// </summary>
    public static List<AttendanceEntry> Read(string json)
        => StoredDocument.Read<List<StoredEntry>>(json, Column).ConvertAll(stored => StoredValue.Read(
            AttendanceEntry.Create(
                EnrollmentId.Create(stored.EnrollmentId),
                DeliveryChoice.FromName(stored.Seat),
                stored.Mark,
                stored.Corrections?.ConvertAll(ReadCorrection),
                stored.Observations?.ConvertAll(note => StoredValue.Read(
                    AttendanceObservation.Create(note.Text, note.RecordedAt), Column))),
            Column));

    private static AttendanceCorrection ReadCorrection(StoredCorrection change)
        => StoredValue.Read(AttendanceCorrection.Restore(
            StoredValue.Read(AttendanceMark.Take(change.PreviousMark), Column),
            StoredValue.Read(AttendanceMark.Take(change.NewMark), Column),
            UserId.Create(change.Author),
            change.CorrectedAt, change.IsAdministrative, change.Reason), Column);

    // Sheets written before ADR 0168 only carry the first three fields.
    private sealed record StoredEntry(Guid EnrollmentId, string Seat, string Mark,
        List<StoredCorrection>? Corrections = null, List<StoredObservation>? Observations = null);

    // Every correction written before administrative access was made by the trainer.
    private sealed record StoredCorrection(string PreviousMark, string NewMark, Guid Author, DateTimeOffset CorrectedAt,
        bool IsAdministrative = false, string? Reason = null);

    private sealed record StoredObservation(string Text, DateTimeOffset RecordedAt);
}
