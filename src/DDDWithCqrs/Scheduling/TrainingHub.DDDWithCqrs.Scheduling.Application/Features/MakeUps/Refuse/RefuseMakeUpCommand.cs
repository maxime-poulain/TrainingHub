using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Refuse;

/// <summary>Refuses a request for a training the caller gives (ADR 0200).</summary>
/// <param name="MakeUpId">The make-up.</param>
public sealed record RefuseMakeUpCommand(Guid MakeUpId) : ICommand<Result>;

/// <summary>Runs <see cref="RefuseMakeUpCommand"/> through the change both stacks share.</summary>
/// <param name="change">The steps of a make-up class.</param>
public sealed class RefuseMakeUpCommandHandler(MakeUpChange change) : ICommandHandler<RefuseMakeUpCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(RefuseMakeUpCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await change.RefuseAsync(request.MakeUpId, cancellationToken);
    }
}
