using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The <c>SeatChanges</c> column: every change of seat a participant made for one occurrence,
/// oldest first, written as one JSON document and rebuilt through the domain's factory.
/// </summary>
/// <remarks>
/// A collection of values is stored as JSON on its owner's row (ADR 0107). Each change is made of
/// value objects — an occurrence, two seats — so the document holds plain parts and each change
/// comes back through its factory (ADR 0115). The order of the document is the order the changes
/// happened in, which is what the seat held for an occurrence is read from (ADR 0142).
/// </remarks>
internal static class SeatChangesDocument
{
    private const string Column = "SeatChanges";

    /// <summary>
    /// Writes the changes of seat of an enrollment as the document its column holds.
    /// </summary>
    public static string Write(List<OccurrenceSeatChange> changes)
        => StoredDocument.Write(changes.ConvertAll(change => new StoredSeatChange(
            change.TrainingOccurrenceId.Value,
            change.PreviousSeat.Name,
            change.NewSeat.Name,
            change.ChangedAt)));

    /// <summary>
    /// Rebuilds the changes of seat of an enrollment from its document, through the domain's factory.
    /// </summary>
    public static List<OccurrenceSeatChange> Read(string json)
        => StoredDocument.Read<List<StoredSeatChange>>(json, Column).ConvertAll(SeatChange);

    private static OccurrenceSeatChange SeatChange(StoredSeatChange stored)
        => StoredValue.Read(
            OccurrenceSeatChange.Create(
                TrainingOccurrenceId.Create(stored.TrainingOccurrenceId),
                DeliveryChoice.FromName(stored.PreviousSeat),
                DeliveryChoice.FromName(stored.NewSeat),
                stored.ChangedAt),
            Column);

    private sealed record StoredSeatChange(
        Guid TrainingOccurrenceId,
        string PreviousSeat,
        string NewSeat,
        DateTimeOffset ChangedAt);
}
