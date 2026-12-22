using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.RoomClosures;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.Declare;

/// <summary>Records a closure of one or several rooms (ADR 0205).</summary>
/// <param name="RoomClosureId">The identifier of the new closure, which the controller publishes.</param>
/// <param name="Request">The rooms, the days and the reason.</param>
public sealed record DeclareRoomClosureCommand(Guid RoomClosureId, RoomClosureRequest Request) : ICommand<Result>;

/// <summary>Runs <see cref="DeclareRoomClosureCommand"/> through the change both stacks share.</summary>
/// <param name="change">The steps of a room closure.</param>
public sealed class DeclareRoomClosureCommandHandler(RoomClosureChange change) : ICommandHandler<DeclareRoomClosureCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(DeclareRoomClosureCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await change.DeclareAsync(RoomClosureId.Create(request.RoomClosureId), request.Request, cancellationToken);
    }
}
