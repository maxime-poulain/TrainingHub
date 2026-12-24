using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.GiveUp;

/// <summary>The colleague who agreed to teach a class gives it up.</summary>
public sealed record GiveUpClassCommand(OwnClassRequest Class) : ICommand<Result>;

/// <summary>Free the colleague's time and tell the trainer. The class awaits cover again.</summary>
public sealed class GiveUpClassCommandHandler(TrainerReplacementChange change)
    : ICommandHandler<GiveUpClassCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(GiveUpClassCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await change.GiveUpAsync(request.Class, cancellationToken);
    }
}
