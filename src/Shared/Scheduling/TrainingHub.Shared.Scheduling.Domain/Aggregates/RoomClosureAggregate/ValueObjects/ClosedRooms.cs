using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.ValueObjects;

/// <summary>
/// The managed rooms one closure concerns: a single room, or every room of a site.
/// </summary>
/// <remarks>
/// No register of sites exists, so a site is closed by naming its rooms (ADR 0205). Each room is
/// kept once, in the order in which every booking locks several rooms.
/// </remarks>
public sealed class ClosedRooms : ValueObject
{
    /// <summary>The most rooms one closure names.</summary>
    public const int Maximum = 50;

    /// <summary>The rooms, each once, in the ordinal order of their codes.</summary>
    public IReadOnlyList<RoomCode> Codes { get; private init; }

    private ClosedRooms(IReadOnlyList<RoomCode> codes)
    {
        Codes = codes;
    }

    /// <summary>Names the rooms to close.</summary>
    /// <param name="codes">The rooms, in any order.</param>
    /// <returns>The rooms, or a refusal when none or too many are named.</returns>
    public static Result<ClosedRooms> Create(IEnumerable<RoomCode> codes)
    {
        ArgumentNullException.ThrowIfNull(codes);

        var rooms = codes.Distinct().OrderBy(room => room.Value, StringComparer.Ordinal).ToList();

        return rooms.Count is > 0 and <= Maximum
            ? Result<ClosedRooms>.Success(new ClosedRooms(rooms.AsReadOnly()))
            : Result<ClosedRooms>.Failure(RoomClosureErrorCodes.InvalidRooms,
                "Name between 1 and 50 rooms to close.");
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents() => Codes;
}
