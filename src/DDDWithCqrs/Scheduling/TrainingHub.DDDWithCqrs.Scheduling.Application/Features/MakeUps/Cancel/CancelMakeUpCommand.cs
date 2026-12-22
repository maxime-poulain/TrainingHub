using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Cancel;

/// <summary>Gives the caller's request, proposal or place up (ADR 0200).</summary>
/// <param name="MakeUpId">The make-up.</param>
public sealed record CancelMakeUpCommand(Guid MakeUpId) : ICommand<Result>;

/// <summary>Runs <see cref="CancelMakeUpCommand"/> through the change both stacks share.</summary>
/// <param name="change">The steps of a make-up class.</param>
public sealed class CancelMakeUpCommandHandler(MakeUpChange change) : ICommandHandler<CancelMakeUpCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(CancelMakeUpCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await change.CancelAsync(request.MakeUpId, cancellationToken);
    }
}
