using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The <c>Commitments</c> column: everything a trainer is committed to, written as one JSON
/// document and rebuilt through the domain's factories.
/// </summary>
/// <remarks>
/// The whole calendar lives on one row, which is what lets its row version settle two reservations
/// racing for the same slot: both rewrite this column, and the second one loses. A commitment
/// names a session, an occurrence and a schedule, so the document holds plain parts and each
/// commitment comes back through its factory (ADR 0107, ADR 0115).
/// </remarks>
internal static class CommitmentsDocument
{
    private const string Column = "Commitments";

    /// <summary>
    /// Writes the commitments of a calendar as the document its column holds.
    /// </summary>
    public static string Write(List<CalendarCommitment> commitments)
        => StoredDocument.Write(commitments.ConvertAll(commitment => new StoredCommitment(
            commitment.TrainingSessionId.Value,
            commitment.TrainingOccurrenceId.Value,
            StoredSchedule.From(commitment.Schedule),
            commitment.Address is { } address ? new StoredAddress(address.Street, address.PostalCode, address.City) : null)));

    /// <summary>
    /// Rebuilds the commitments of a calendar from their document, through the domain's factories.
    /// </summary>
    public static List<CalendarCommitment> Read(string json)
        => StoredDocument.Read<List<StoredCommitment>>(json, Column).ConvertAll(Commitment);

    private static CalendarCommitment Commitment(StoredCommitment stored)
        => StoredValue.Read(
            CalendarCommitment.Create(
                TrainingSessionId.Create(stored.TrainingSessionId),
                TrainingOccurrenceId.Create(stored.TrainingOccurrenceId),
                stored.Schedule.ToSchedule(Column),
                stored.Address is { } address
                    ? StoredValue.Read(PostalAddress.Create(address.Street, address.PostalCode, address.City), Column)
                    : null),
            Column);

    private sealed record StoredCommitment(
        Guid TrainingSessionId, Guid TrainingOccurrenceId, StoredSchedule Schedule, StoredAddress? Address);

    private sealed record StoredAddress(string Street, string PostalCode, string City);
}
