using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Cancel;

/// <summary>Call off one class for good while its session goes on.</summary>
/// <param name="Cancellation">The class, the start that was confirmed and why.</param>
/// <param name="Administration">Whether the administration asks.</param>
public sealed record CancelOccurrenceCommand(CancelOccurrenceRequest Cancellation, bool Administration) : ICommand<Result>;

/// <summary>Free the trainer and stage the notice in one Scheduling transaction.</summary>
public sealed class CancelOccurrenceCommandHandler(OccurrenceCancellationChange change)
    : ICommandHandler<CancelOccurrenceCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(CancelOccurrenceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await change.CancelAsync(request.Cancellation, request.Administration, cancellationToken);
    }
}
