using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// Where one occurrence is held onsite: the place, and the seats of its room (ADR 0195).
/// </summary>
/// <remarks>
/// The two change together. Another room rarely has the same number of seats, and an address without
/// its capacity would let the room be oversold.
/// </remarks>
public sealed class OccurrenceVenue : ValueObject
{
    /// <summary>The place.</summary>
    public TrainingLocation Location { get; private init; }

    /// <summary>The seats of its room.</summary>
    public Capacity Capacity { get; private init; }

    private OccurrenceVenue(TrainingLocation location, Capacity capacity)
    {
        Location = location;
        Capacity = capacity;
    }

    /// <summary>
    /// Joins a place and the seats of its room.
    /// </summary>
    /// <param name="location">The place.</param>
    /// <param name="capacity">The seats of its room.</param>
    /// <returns>The venue. Both parts are valid already, so nothing refuses it today.</returns>
    public static Result<OccurrenceVenue> Create(TrainingLocation location, Capacity capacity)
    {
        ArgumentNullException.ThrowIfNull(location);
        ArgumentNullException.ThrowIfNull(capacity);

        return Result<OccurrenceVenue>.Success(new OccurrenceVenue(location, capacity));
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Location;
        yield return Capacity;
    }
}
