using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.RoomClosures;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>
/// Closes rooms for a period and opens them again, once for both stacks (ADR 0205).
/// </summary>
/// <remarks>
/// A closure takes the lock every booking of its rooms takes. A booking that saved first is among the
/// classes the closure affects; one that comes after reads the closure and is refused.
/// </remarks>
public sealed class RoomClosureChange(
    IRoomClosureRepository closures,
    ITrainingSessionRepository sessions,
    ICurrentUserService caller,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>Records a closure of one or several rooms.</summary>
    /// <param name="roomClosureId">The identifier of the new closure.</param>
    /// <param name="request">The rooms, the days and the reason.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or everything that is wrong with the request.</returns>
    public async Task<Result> DeclareAsync(RoomClosureId roomClosureId, RoomClosureRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await Build(roomClosureId, request).MatchAsync(
            async closure => await SaveLockedAsync(closure, cancellationToken),
            Result.FailureAsync);
    }

    /// <summary>Opens the rooms of a closure again.</summary>
    /// <param name="roomClosureId">The closure.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the closure cannot be lifted.</returns>
    public async Task<Result> LiftAsync(Guid roomClosureId, CancellationToken cancellationToken)
    {
        if (await closures.GetByIdAsync(RoomClosureId.Create(roomClosureId), cancellationToken) is not { } closure)
        {
            return Result.Failure(ErrorCodes.NotFound, "Room closure not found.");
        }

        return await closure.Lift(UserId.Create(caller.UserId), clock.GetUtcNow()).MatchAsync(
            async () =>
            {
                closures.Update(closure);
                try
                {
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                    return Result.Success();
                }
                catch (ConcurrencyConflictException)
                {
                    return Result.Failure(ErrorCodes.ConcurrencyConflict,
                        "This closure changed since it was read. Read it again before lifting it.");
                }
            },
            Result.FailureAsync);
    }

    private Result<RoomClosure> Build(RoomClosureId id, RoomClosureRequest request)
    {
        var errors = new ErrorCollection();
        var codes = new List<RoomCode>();
        ClosurePeriod? period = null;
        ClosureReason? reason = null;

        foreach (var code in request.Rooms)
        {
            RoomCode.Create(code).Switch(codes.Add, errors.AddErrors);
        }

        ClosurePeriod.Create(request.FirstDay, request.LastDay).Switch(value => period = value, errors.AddErrors);
        ClosureReason.Create(request.Reason).Switch(value => reason = value, errors.AddErrors);

        return errors.Any()
            ? Result<RoomClosure>.Failure(errors)
            : ClosedRooms.Create(codes).Bind(rooms =>
                RoomClosure.Declare(id, rooms, period!, reason!, UserId.Create(caller.UserId), clock.GetUtcNow()));
    }

    private async Task<Result> SaveLockedAsync(RoomClosure closure, CancellationToken cancellationToken)
    {
        // The first lock opens the transaction and the others join it, so all of them are held until
        // the closure is visible. Every use case that locks several rooms takes them in this order.
        var locks = new List<ICommitmentLock>();
        try
        {
            foreach (var room in closure.Rooms.Codes)
            {
                locks.Add(await sessions.LockRoomAsync(room, cancellationToken));
            }

            closures.Add(closure);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await locks[0].CommitAsync(cancellationToken);

            return Result.Success();
        }
        finally
        {
            foreach (var roomLock in Enumerable.Reverse(locks))
            {
                await roomLock.DisposeAsync();
            }
        }
    }
}
