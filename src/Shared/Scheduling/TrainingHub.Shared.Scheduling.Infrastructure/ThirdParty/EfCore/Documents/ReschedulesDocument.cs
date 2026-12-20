using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The <c>Reschedules</c> column: the history of an occurrence, oldest first, written as one JSON
/// document and rebuilt through the domain's factories.
/// </summary>
/// <remarks>
/// A collection of values is stored as JSON on its owner's row (ADR 0107). These values are made
/// of value objects — two schedules, a reason, an account, an optional note — so the document
/// holds plain parts and each reschedule comes back through its factory (ADR 0115).
/// </remarks>
internal static class ReschedulesDocument
{
    private const string Column = "Reschedules";

    /// <summary>
    /// Writes the history of an occurrence as the document its column holds.
    /// </summary>
    public static string Write(List<OccurrenceReschedule> reschedules)
        => StoredDocument.Write(reschedules.ConvertAll(reschedule => new StoredReschedule(
            StoredSchedule.From(reschedule.PreviousSchedule),
            StoredSchedule.From(reschedule.NewSchedule),
            reschedule.Reason.Name,
            reschedule.RescheduledBy.Value,
            reschedule.RescheduledAt,
            reschedule.Note?.Value,
            reschedule.PostponedAt)));

    /// <summary>
    /// Rebuilds the history of an occurrence from its document, through the domain's factories.
    /// </summary>
    public static List<OccurrenceReschedule> Read(string json)
        => StoredDocument.Read<List<StoredReschedule>>(json, Column).ConvertAll(Reschedule);

    private static OccurrenceReschedule Reschedule(StoredReschedule stored)
        => StoredValue.Read(
            OccurrenceReschedule.Create(
                stored.PreviousSchedule.ToSchedule(Column),
                stored.NewSchedule.ToSchedule(Column),
                RescheduleReason.FromName(stored.Reason),
                UserId.Create(stored.RescheduledBy),
                stored.RescheduledAt,
                stored.Note is null ? null : StoredValue.Read(RescheduleNote.Create(stored.Note), Column),
                stored.PostponedAt),
            Column);

    private sealed record StoredReschedule(
        StoredSchedule PreviousSchedule,
        StoredSchedule NewSchedule,
        string Reason,
        Guid RescheduledBy,
        DateTimeOffset RescheduledAt,
        string? Note,
        DateTimeOffset? PostponedAt = null);
}
