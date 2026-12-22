using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The <c>Rooms</c> column: the rooms of a closure, as a JSON list of their codes.
/// </summary>
internal static class ClosedRoomsDocument
{
    private const string Column = "Rooms";

    /// <summary>
    /// Writes the rooms as the document their column holds.
    /// </summary>
    public static string Write(ClosedRooms rooms)
        => StoredDocument.Write(rooms.Codes.Select(room => room.Value).ToList());

    /// <summary>
    /// Rebuilds the rooms from the document their column holds.
    /// </summary>
    public static ClosedRooms Read(string json)
        => StoredValue.Read(
            ClosedRooms.Create(StoredDocument.Read<List<string>>(json, Column)
                .ConvertAll(code => StoredValue.Read(RoomCode.Create(code), Column))), Column);
}
