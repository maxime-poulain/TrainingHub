using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.RequestReturn;

/// <summary>The trainer asks the colleague who agreed to teach a class to give it back.</summary>
public sealed record RequestClassReturnCommand(OwnClassRequest Class) : ICommand<Result>;

/// <summary>Record the question and tell the colleague. The class stays theirs.</summary>
public sealed class RequestClassReturnCommandHandler(TrainerReplacementChange change)
    : ICommandHandler<RequestClassReturnCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(RequestClassReturnCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await change.RequestReturnAsync(request.Class, cancellationToken);
    }
}
