using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate;

/// <summary>
/// Reads and stages room closures.
/// </summary>
/// <remarks>
/// Staging only; the use case commits through <see cref="ISchedulingUnitOfWork"/>. What a booking asks
/// about closures is asked of <see cref="ITrainingSessionRepository"/>, beside the bookings themselves.
/// </remarks>
public interface IRoomClosureRepository
{
    /// <summary>Finds a closure, or <see langword="null"/> when there is none.</summary>
    /// <param name="id">The closure.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The closure, or <see langword="null"/>.</returns>
    Task<RoomClosure?> GetByIdAsync(RoomClosureId id, CancellationToken cancellationToken = default);

    /// <summary>Finds the published sessions with a class still to start in one of the rooms during the period.</summary>
    /// <param name="rooms">The rooms closed.</param>
    /// <param name="period">The days they are closed.</param>
    /// <param name="now">The instant after which a class is still to start.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The sessions, each once.</returns>
    Task<IReadOnlyList<TrainingSession>> GetAffectedSessionsAsync(
        ClosedRooms rooms, ClosurePeriod period, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>Stages a new closure.</summary>
    /// <param name="closure">The closure.</param>
    void Add(RoomClosure closure);

    /// <summary>Marks a closure read in this scope as changed.</summary>
    /// <param name="closure">The closure.</param>
    void Update(RoomClosure closure);
}
