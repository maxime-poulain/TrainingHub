using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Discard;

/// <summary>
/// Discards one of the caller's drafts, which leaves no trace.
/// </summary>
/// <remarks>
/// An action rather than an edit, so it carries no version (ADR 0010). Only a draft is discarded:
/// it was promised to nobody, while a published session is canceled instead.
/// </remarks>
public sealed class DiscardTrainingSessionCommand : ICommand<Result>
{
    /// <summary>
    /// The draft to discard.
    /// </summary>
    public Guid TrainingSessionId { get; init; }
}

/// <summary>
/// Handles <see cref="DiscardTrainingSessionCommand"/>.
/// </summary>
/// <remarks>
/// The draft gives its hours back to its trainer's calendar, so
/// <see cref="OwnTrainingSessionChange.DecideWithTheCalendarAsync"/> loads both, asks
/// <see cref="TrainingSessionPlanningDomainService.Discard"/>, and deletes the draft with the
/// calendar's change, in one save (ADR 0117).
/// </remarks>
/// <param name="trainingSessionRepository">Where the session is loaded and deleted.</param>
/// <param name="trainerCalendarRepository">Where the trainer's calendar is loaded and staged.</param>
/// <param name="currentUserService">The caller, as a trainer, who must be the session's.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
public sealed class DiscardTrainingSessionCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    ITrainerCalendarRepository trainerCalendarRepository,
    ICurrentUserService currentUserService,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<DiscardTrainingSessionCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(DiscardTrainingSessionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await OwnTrainingSessionChange.DecideWithTheCalendarAsync(
            trainingSessionRepository,
            trainerCalendarRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            request.TrainingSessionId,
            TrainingSessionPlanningDomainService.Discard,
            cancellationToken);
    }
}
