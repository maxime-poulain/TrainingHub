using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Answer;

/// <summary>Answer an invitation for selected occurrences.</summary>
public sealed record AnswerTrainerReplacementCommand(Guid TrainingSessionId, Guid InvitationId, bool Accept) : ICommand<Result>;

/// <summary>Apply a single decision together with its calendar changes.</summary>
public sealed class AnswerTrainerReplacementCommandHandler(TrainerReplacementChange change)
    : ICommandHandler<AnswerTrainerReplacementCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(AnswerTrainerReplacementCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await change.AnswerAsync(request.TrainingSessionId, request.InvitationId, request.Accept, cancellationToken);
    }
}
