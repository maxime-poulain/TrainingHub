using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The <c>CanceledOccurrences</c> column: the occurrences a session called off, in the order they
/// were, written as one JSON document and rebuilt through the domain's factories (ADR 0194).
/// </summary>
/// <remarks>
/// The occurrence's own row is deleted with it, so this document keeps everything that row said of
/// a class nobody attended: its slot, its earlier moves and places and its postponement (ADR 0115).
/// </remarks>
internal static class CanceledOccurrencesDocument
{
    private const string Column = "CanceledOccurrences";

    /// <summary>
    /// Writes the occurrences called off as the document their column holds.
    /// </summary>
    public static string Write(IReadOnlyCollection<CanceledOccurrence> occurrences)
        => StoredDocument.Write(occurrences.Select(occurrence => new StoredCanceledOccurrence(
            occurrence.TrainingOccurrenceId.Value,
            StoredSchedule.From(occurrence.Schedule),
            StoredCancellation.From(occurrence.Cancellation),
            occurrence.PostponedAt,
            [.. occurrence.Reschedules.Select(StoredReschedule.From)],
            [.. occurrence.VenueChanges.Select(StoredVenueChange.From)])).ToList());

    /// <summary>
    /// Rebuilds the occurrences called off from their document.
    /// </summary>
    public static IReadOnlyCollection<CanceledOccurrence> Read(string json)
        => StoredDocument.Read<List<StoredCanceledOccurrence>>(json, Column).ConvertAll(stored => StoredValue.Read(CanceledOccurrence.Create(
            TrainingOccurrenceId.Create(stored.TrainingOccurrenceId),
            stored.Schedule.ToSchedule(Column),
            StoredValue.Read(stored.Cancellation.ToCancellation(Column), Column),
            stored.PostponedAt,
            stored.Reschedules.Select(reschedule => StoredValue.Read(reschedule.ToReschedule(Column), Column)),
            stored.VenueChanges.Select(change => StoredValue.Read(change.ToVenueChange(Column), Column))), Column));

    private sealed record StoredCanceledOccurrence(
        Guid TrainingOccurrenceId,
        StoredSchedule Schedule,
        StoredCancellation Cancellation,
        DateTimeOffset? PostponedAt,
        List<StoredReschedule> Reschedules,
        List<StoredVenueChange> VenueChanges);
}
