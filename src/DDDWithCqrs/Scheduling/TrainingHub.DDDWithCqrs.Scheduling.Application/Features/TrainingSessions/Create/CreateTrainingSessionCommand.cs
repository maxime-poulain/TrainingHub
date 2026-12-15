using TrainingHub.Shared;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Create;

/// <summary>
/// Starts a session for a training, as a draft.
/// </summary>
/// <remarks>
/// One fact besides the identifier it mints, because a draft promises nothing: everything else a
/// session must have is asked for when it is published. No trainer either: the session's trainer
/// is the trainer who owns the training, which the handler reads from the Training Catalog.
/// </remarks>
public sealed class CreateTrainingSessionCommand : ICommand<Result>
{
    /// <summary>
    /// The identifier of the session, minted with the command so the caller can address what a
    /// bare <see cref="Result"/> cannot hand back.
    /// </summary>
    public Guid TrainingSessionId { get; init; } = Guid.NewGuid();

    /// <summary>
    /// The training the session will deliver.
    /// </summary>
    public Guid TrainingId { get; init; }
}

/// <summary>
/// Handles <see cref="CreateTrainingSessionCommand"/>.
/// </summary>
/// <remarks>
/// The session's trainer is the trainer who owns the training. That fact belongs to the Training
/// Catalog, which this context may not reference, so it is asked through
/// <see cref="ITrainingOwnerQuery"/> (ADR 0116, ADR 0120). A training that does not exist and a
/// training that is somebody else's answer the same thing, because to this caller they are the
/// same thing: not a training a session can be started for.
/// </remarks>
/// <param name="trainingSessionRepository">Where the draft is staged.</param>
/// <param name="trainingOwnerQuery">The Catalog's answer to which trainer owns a training.</param>
/// <param name="trainingIndicativePriceQuery">
/// The Catalog's answer to what a training usually costs, which the draft starts from (ADR 0125).
/// </param>
/// <param name="currentUserService">The caller, as a trainer.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
public sealed class CreateTrainingSessionCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    ITrainingOwnerQuery trainingOwnerQuery,
    ITrainingIndicativePriceQuery trainingIndicativePriceQuery,
    ICurrentUserService currentUserService,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<CreateTrainingSessionCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or <see cref="ErrorCodes.NotFound"/> when the caller owns no such training.</returns>
    public async ValueTask<Result> Handle(CreateTrainingSessionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var trainerId = TrainerId.Create(currentUserService.TrainerId);
        var ownerId = await trainingOwnerQuery.GetOwnerIdAsync(request.TrainingId, cancellationToken);

        // No owner at all and another owner are the same refusal: no answer tells them apart.
        if (ownerId != trainerId.Value)
        {
            return Result.Failure(ErrorCodes.NotFound, $"Training with id `{request.TrainingId}` not found.");
        }

        var trainingSession = TrainingSession.CreateDraft(
            TrainingSessionId.Create(request.TrainingSessionId),
            TrainingId.Create(request.TrainingId),
            trainerId,
            await StartingPriceFactory.FromTheTrainingAsync(trainingIndicativePriceQuery, request.TrainingId, cancellationToken));

        trainingSessionRepository.Add(trainingSession);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
