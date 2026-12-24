using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Confirm;

/// <summary>Confirms the class proposed to the caller, whose place was held for them (ADR 0200).</summary>
/// <param name="MakeUpId">The proposal.</param>
/// <param name="Confirmation">The date, the seat and the short trip the caller accepts.</param>
public sealed record ConfirmMakeUpCommand(Guid MakeUpId, MakeUpConfirmationRequest Confirmation) : ICommand<Result>;

/// <summary>Runs <see cref="ConfirmMakeUpCommand"/> through the change both stacks share.</summary>
/// <param name="change">The steps of a make-up class.</param>
public sealed class ConfirmMakeUpCommandHandler(MakeUpChange change) : ICommandHandler<ConfirmMakeUpCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(ConfirmMakeUpCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await change.ConfirmAsync(request.MakeUpId, request.Confirmation, cancellationToken);
    }
}
