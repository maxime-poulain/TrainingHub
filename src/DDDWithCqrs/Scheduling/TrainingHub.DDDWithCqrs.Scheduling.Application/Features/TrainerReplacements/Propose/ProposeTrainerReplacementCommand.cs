using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Propose;

/// <summary>Propose an invitation for selected occurrences.</summary>
public sealed record ProposeTrainerReplacementCommand(ReplacementProposalRequest Proposal, bool Administration) : ICommand<Result>;

/// <summary>Apply a single decision together with its calendar changes.</summary>
public sealed class ProposeTrainerReplacementCommandHandler(TrainerReplacementChange change)
    : ICommandHandler<ProposeTrainerReplacementCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(ProposeTrainerReplacementCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await change.ProposeAsync(request.Proposal, request.Administration, cancellationToken);
    }
}
