using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Propose;

/// <summary>Designates a class of the caller's session as equivalent to the missed one (ADR 0200).</summary>
/// <param name="MakeUpId">The request.</param>
/// <param name="Host">The class.</param>
public sealed record ProposeMakeUpCommand(Guid MakeUpId, MakeUpClassRequest Host) : ICommand<Result>;

/// <summary>Runs <see cref="ProposeMakeUpCommand"/> through the change both stacks share.</summary>
/// <param name="change">The steps of a make-up class.</param>
public sealed class ProposeMakeUpCommandHandler(MakeUpChange change) : ICommandHandler<ProposeMakeUpCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(ProposeMakeUpCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await change.ProposeAsync(request.MakeUpId, request.Host, cancellationToken);
    }
}
