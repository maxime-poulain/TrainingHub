using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The <c>VenueChanges</c> column: the places an occurrence was moved to, written as one JSON
/// document and rebuilt through the domain's factories (ADR 0195).
/// </summary>
/// <remarks>
/// Written with the latest change first, where the entity keeps it last. The place in force then has
/// a fixed path in the document, which the room's computed column reads.
/// </remarks>
internal static class VenueChangesDocument
{
    private const string Column = "VenueChanges";

    /// <summary>
    /// Writes the changes as the document their column holds.
    /// </summary>
    public static string Write(IReadOnlyCollection<VenueChange> changes)
        => StoredDocument.Write(changes.Reverse().Select(StoredVenueChange.From).ToList());

    /// <summary>
    /// Rebuilds the changes from their document, oldest first.
    /// </summary>
    public static List<VenueChange> Read(string json)
        => [.. StoredDocument.Read<List<StoredVenueChange>>(json, Column)
            .Select(stored => StoredValue.Read(stored.ToVenueChange(Column), Column)).Reverse()];
}
