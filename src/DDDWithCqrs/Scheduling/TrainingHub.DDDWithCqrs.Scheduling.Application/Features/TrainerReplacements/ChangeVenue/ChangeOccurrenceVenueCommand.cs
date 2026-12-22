using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.ChangeVenue;

/// <summary>Hold one class of a published session in another place.</summary>
/// <param name="Move">The class, the start that was confirmed, its new place and why.</param>
/// <param name="Administration">Whether the administration asks.</param>
public sealed record ChangeOccurrenceVenueCommand(ChangeOccurrenceVenueRequest Move, bool Administration) : ICommand<Result>;

/// <summary>Check the trainer's journeys, book the room and stage the notice in one Scheduling transaction.</summary>
public sealed class ChangeOccurrenceVenueCommandHandler(OccurrenceVenueChange change)
    : ICommandHandler<ChangeOccurrenceVenueCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(ChangeOccurrenceVenueCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await change.ChangeAsync(request.Move, request.Administration, cancellationToken);
    }
}
