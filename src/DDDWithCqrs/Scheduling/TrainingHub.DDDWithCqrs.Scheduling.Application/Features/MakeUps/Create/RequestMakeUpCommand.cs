using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Create;

/// <summary>Asks to make up a class the caller was marked absent from (ADR 0200).</summary>
/// <param name="MakeUpId">The identifier of the new make-up, which the controller publishes.</param>
/// <param name="Request">The missed class, and the class wished for.</param>
public sealed record RequestMakeUpCommand(Guid MakeUpId, MakeUpRequest Request) : ICommand<Result>;

/// <summary>Runs <see cref="RequestMakeUpCommand"/> through the change both stacks share.</summary>
/// <param name="change">The steps of a make-up class.</param>
public sealed class RequestMakeUpCommandHandler(MakeUpChange change) : ICommandHandler<RequestMakeUpCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(RequestMakeUpCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await change.RequestAsync(MakeUpId.Create(request.MakeUpId), request.Request, cancellationToken);
    }
}
