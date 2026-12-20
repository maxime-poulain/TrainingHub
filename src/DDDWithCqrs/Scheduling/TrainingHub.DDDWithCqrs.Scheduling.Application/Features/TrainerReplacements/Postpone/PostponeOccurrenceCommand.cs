using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Postpone;

/// <summary>Declare a certain postponement independently of any invitation.</summary>
public sealed record PostponeOccurrenceCommand(PostponeOccurrenceRequest Appointment, bool Administration) : ICommand<Result>;

/// <summary>Release the appointment and stage the notice in one Scheduling transaction.</summary>
public sealed class PostponeOccurrenceCommandHandler(TrainerReplacementChange change)
    : ICommandHandler<PostponeOccurrenceCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(PostponeOccurrenceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await change.PostponeAsync(request.Appointment, request.Administration, cancellationToken);
    }
}
