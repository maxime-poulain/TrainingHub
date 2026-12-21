using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Publish;

/// <summary>
/// Offers one of the caller's draft sessions for enrollment.
/// </summary>
/// <remarks>
/// An action on the session rather than an edit of what it says, so it carries no version: the
/// session refuses by name to be published twice (ADR 0010).
/// </remarks>
public sealed class PublishTrainingSessionCommand : ICommand<Result>
{
    /// <summary>
    /// The session to publish.
    /// </summary>
    public Guid TrainingSessionId { get; init; }
}

/// <summary>
/// Handles <see cref="PublishTrainingSessionCommand"/>.
/// </summary>
/// <remarks>
/// The session decides, at the instant the handler read, and asks for itself whether its training
/// is on offer through <see cref="ITrainingOffer"/> (ADR 0119); <see cref="OwnTrainingSessionChange"/>
/// guards and saves it.
/// </remarks>
/// <param name="trainingSessionRepository">Where the session is loaded and staged.</param>
/// <param name="trainerCalendarRepository">Where the trainer's commitments are checked.</param>
/// <param name="currentUserService">The caller, as a trainer, who must be the session's.</param>
/// <param name="trainingOffer">The Catalog's answer to whether a training is on offer.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
public sealed class PublishTrainingSessionCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    ITrainerCalendarRepository trainerCalendarRepository,
    ICurrentUserService currentUserService,
    ITrainingOffer trainingOffer,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<PublishTrainingSessionCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(PublishTrainingSessionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();

        return await OwnTrainingSessionChange.PublishAsync(
            trainingSessionRepository,
            trainerCalendarRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            request.TrainingSessionId,
            UserId.Create(currentUserService.UserId),
            trainingOffer,
            now,
            cancellationToken);
    }
}
