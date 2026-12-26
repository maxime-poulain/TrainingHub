using TrainingHub.Shared;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Application.Changes;
using TrainingHub.Shared.Catalog.Application.Factories;

namespace TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainings.Edit;

/// <summary>
/// Asks that a training be edited and, when a status is named, moved to it in the same save.
/// </summary>
public sealed class EditTrainingCommand : ICommand<Result>
{
    /// <summary>
    /// The training to edit.
    /// </summary>
    public Guid TrainingId { get; init; }

    /// <summary>
    /// The version the caller read the training at, taken from the <c>If-Match</c> header by the
    /// API layer.
    /// </summary>
    public byte[] ExpectedVersion { get; init; } = [];

    /// <summary>
    /// The training's title, as the caller sent it. Bounds are enforced by the value object,
    /// not here.
    /// </summary>
    public string Title { get; init; } = null!;

    /// <summary>
    /// The topic names to file the training under. Unknown names are a validation error, not
    /// an exception — topics are a closed set the domain owns.
    /// </summary>
    public List<string> Topics { get; init; } = [];

    /// <summary>
    /// The training's description, as the caller sent it, or <see langword="null"/> for none.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// What a participant needs beforehand, as the caller sent it, or <see langword="null"/>.
    /// </summary>
    public string? Prerequisites { get; init; }

    /// <summary>
    /// What a participant leaves with, as the caller sent it, or <see langword="null"/>.
    /// </summary>
    public string? AcquiredSkills { get; init; }

    /// <summary>
    /// What the training usually costs, as its trainer suggests it, or <see langword="null"/> to
    /// suggest nothing.
    /// </summary>
    public IndicativePriceParts? IndicativePrice { get; init; }

    /// <summary>
    /// The name of the status the training has once it is saved, <c>Draft</c> or
    /// <c>Published</c>, or <see langword="null"/> to leave it where it stands (ADR 0226).
    /// </summary>
    public string? Status { get; init; }
}

/// <summary>
/// Runs <see cref="EditTrainingCommand"/>.
/// </summary>
public sealed class EditTrainingCommandHandler(
    ITrainingRepository trainingRepository,
    IUniquenessTitleChecker titleChecker,
    ITrainerStanding trainerStanding,
    ITrainingCounter trainingCounter,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork)
    : ICommandHandler<EditTrainingCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    public async ValueTask<Result> Handle(
        EditTrainingCommand request,
        CancellationToken cancellationToken)
    {
        var training = await trainingRepository.GetByIdAsync(
            TrainingId.Create(request.TrainingId), cancellationToken);

        if (training == null)
        {
            return Result.Failure(ErrorCodes.NotFound,
                $"Training with id `{request.TrainingId}` not found.");
        }

        if (!training.IsAtVersion(request.ExpectedVersion))
        {
            return Result.Failure(ErrorCodes.ConcurrencyConflict, ConcurrencyMessage);
        }

        var status = request.Status is null ? null : TrainingStatus.FromName(request.Status);

        // Only an edition that publishes takes a place in the quota, so only that one waits for the
        // trainer's other writers (ADR 0163).
        await using var quota = TrainingEdition.Publishes(training, status)
            ? await trainingRepository.LockQuotaAsync(training.TrainerId, cancellationToken)
            : null;

        var detailsResult = TrainingDetailsFactory.Create(
            request.Title, request.Description, request.Prerequisites, request.AcquiredSkills, request.Topics, request.IndicativePrice);

        var result = await detailsResult.MatchAsync(
            async details => await TrainingEdition.ApplyAsync(
                training,
                details,
                status,
                timeProvider.GetUtcNow(),
                titleChecker,
                trainerStanding,
                trainingCounter,
                cancellationToken),
            Result.FailureAsync);

        return await result.MatchAsync<Result>(
            onSuccess: async () =>
            {
                trainingRepository.Update(training);
                try
                {
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                    if (quota is not null)
                    {
                        await quota.CommitAsync(cancellationToken);
                    }
                }
                catch (UniqueConstraintViolationException)
                {
                    // A concurrent request slipped past the uniqueness pre-check;
                    // the unique index is the authoritative guard, so a lost race
                    // is the same business failure as a detected duplicate.
                    return Result.Failure(TrainingErrorCodes.DuplicateTitle,
                        "A training with the same title already exists for this trainer.");
                }
                catch (ConcurrencyConflictException)
                {
                    // Same layering for the version: the concurrency token is the
                    // authoritative guard behind the pre-check above.
                    return Result.Failure(ErrorCodes.ConcurrencyConflict, ConcurrencyMessage);
                }
                return Result.Success();
            },
            onFailure: Result.FailureAsync);
    }

    private const string ConcurrencyMessage =
        "The training was modified by someone else since it was read. Reload it and try again.";
}
