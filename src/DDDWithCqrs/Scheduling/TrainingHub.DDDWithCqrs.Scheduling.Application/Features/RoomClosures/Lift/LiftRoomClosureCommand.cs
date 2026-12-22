using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.Lift;

/// <summary>Opens the rooms of a closure again (ADR 0205).</summary>
/// <param name="RoomClosureId">The closure.</param>
public sealed record LiftRoomClosureCommand(Guid RoomClosureId) : ICommand<Result>;

/// <summary>Runs <see cref="LiftRoomClosureCommand"/> through the change both stacks share.</summary>
/// <param name="change">The steps of a room closure.</param>
public sealed class LiftRoomClosureCommandHandler(RoomClosureChange change) : ICommandHandler<LiftRoomClosureCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(LiftRoomClosureCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await change.LiftAsync(request.RoomClosureId, cancellationToken);
    }
}
