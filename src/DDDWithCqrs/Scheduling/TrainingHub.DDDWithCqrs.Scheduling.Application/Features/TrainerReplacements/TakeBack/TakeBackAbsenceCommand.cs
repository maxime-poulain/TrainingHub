using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.TakeBack;

/// <summary>The trainer teaches a class they had reported they would miss.</summary>
public sealed record TakeBackAbsenceCommand(OwnClassRequest Class, bool Administration) : ICommand<Result>;

/// <summary>End the search for a colleague and the absence in one Scheduling transaction.</summary>
public sealed class TakeBackAbsenceCommandHandler(TrainerReplacementChange change)
    : ICommandHandler<TakeBackAbsenceCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(TakeBackAbsenceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await change.TakeBackAbsenceAsync(request.Class, request.Administration, cancellationToken);
    }
}
