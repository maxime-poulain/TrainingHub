using TrainingHub.Shared;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;

namespace TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.Publish;

/// <summary>
/// Asks that a draft be offered to the public (ADR 0050, ADR 0226).
/// </summary>
public sealed class PublishTrainingCommand(Guid trainingId) : ICommand<Result>
{
    /// <summary>
    /// The training to publish.
    /// </summary>
    public Guid TrainingId { get; init; } = trainingId;
}

/// <summary>
/// Runs <see cref="PublishTrainingCommand"/>.
/// </summary>
/// <remarks>
/// Every rule is the aggregate's — already published, suspended, full, incomplete — so this
/// handler loads, asks, and saves. It answers a bare <see cref="Result"/> like every command: what
/// the training now looks like is read back with a query.
/// </remarks>
public sealed class PublishTrainingCommandHandler(
    ITrainingRepository trainingRepository,
    ITrainerStanding trainerStanding,
    ITrainingCounter trainingCounter,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork)
    : ICommandHandler<PublishTrainingCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    public async ValueTask<Result> Handle(PublishTrainingCommand request, CancellationToken cancellationToken)
    {
        var training = await trainingRepository.GetByIdAsync(TrainingId.Create(request.TrainingId), cancellationToken);

        if (training is null)
        {
            return Result.Failure(ErrorCodes.NotFound, $"Training with id `{request.TrainingId}` not found.");
        }

        await using var quota = await trainingRepository.LockQuotaAsync(training.TrainerId, cancellationToken);
        var result = await training.PublishAsync(
            timeProvider.GetUtcNow(), trainerStanding, trainingCounter, cancellationToken);

        return await result.MatchAsync(
            onSuccess: async () =>
            {
                trainingRepository.Update(training);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                await quota.CommitAsync(cancellationToken);
                return Result.Success();
            },
            onFailure: Result.FailureAsync);
    }
}
