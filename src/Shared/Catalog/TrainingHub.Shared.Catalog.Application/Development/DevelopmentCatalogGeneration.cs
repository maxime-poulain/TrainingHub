using System.Transactions;
using TrainingHub.Shared.Catalog.Application.Factories;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Catalog.Application.Development;

/// <summary>
/// Adds made-up trainers and their trainings to a development database, the step both stacks'
/// use cases go through (ADR 0219).
/// </summary>
/// <remarks>
/// Every trainer and training is built by the domain's own factories, as ADR 0079 asks of the
/// written catalog. Each trainer is one transaction: the account, the trainer and the trainings
/// are written together or not at all, and the trainers already written stay.
/// </remarks>
public static class DevelopmentCatalogGeneration
{
    /// <summary>
    /// Adds <paramref name="trainers"/> new trainers with their trainings.
    /// </summary>
    /// <returns>Success, or the refusal of the first trainer the domain would not have.</returns>
    public static async Task<Result> AddAsync(
        int trainers,
        IGeneratedTrainerSource source,
        IDevelopmentAccounts accounts,
        ITrainerRepository trainerRepository,
        ITrainingRepository trainingRepository,
        IUniquenessTitleChecker titleChecker,
        ITrainingCounter trainingCounter,
        ITrainerStanding trainerStanding,
        ITrainerVerification trainerVerification,
        IUnitOfWork unitOfWork,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(trainerRepository);
        ArgumentNullException.ThrowIfNull(trainingRepository);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        var result = Result.Success();

        foreach (var drawn in source.Draw(trainers))
        {
            result = await result.MatchAsync(
                async () => await AddOneAsync(drawn),
                Result.FailureAsync);
        }

        return result;

        async Task<Result> AddOneAsync(GeneratedTrainer drawn)
        {
            // A trainer nobody else can see yet, so their quota needs no lock (ADR 0163).
            using var transaction = new TransactionScope(
                TransactionScopeOption.Required,
                new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted },
                TransactionScopeAsyncFlowOption.Enabled);

            var userId = await accounts.OpenAsync(drawn, cancellationToken);

            var profileResult = TrainerProfileFactory.Create(
                drawn.Firstname, drawn.Lastname, drawn.Email, drawn.Bio);

            var additionResult = await profileResult.MatchAsync(
                async profile =>
                {
                    var trainer = Trainer.Create(
                        TrainerId.Generate(),
                        UserId.Create(userId),
                        profile.Name,
                        profile.ContactEmail,
                        profile.Bio);

                    trainerRepository.Add(trainer);

                    // Saved before the first training: the verification port reads the database.
                    await unitOfWork.SaveChangesAsync(cancellationToken);

                    return await AddTrainingsAsync(trainer.Id, drawn.Trainings);
                },
                Result.FailureAsync);

            return await additionResult.MatchAsync(
                async () =>
                {
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                    transaction.Complete();
                    return Result.Success();
                },
                Result.FailureAsync);
        }

        async Task<Result> AddTrainingsAsync(TrainerId trainerId, IReadOnlyList<GeneratedTraining> drawn)
        {
            var trainingsResult = Result.Success();

            foreach (var training in drawn)
            {
                trainingsResult = await trainingsResult.MatchAsync(
                    async () => await AddTrainingAsync(trainerId, training),
                    Result.FailureAsync);
            }

            return trainingsResult;
        }

        async Task<Result> AddTrainingAsync(TrainerId trainerId, GeneratedTraining drawn)
        {
            var detailsResult = TrainingDetailsFactory.Create(
                drawn.Title, drawn.Description, drawn.Prerequisites, drawn.AcquiredSkills, drawn.Topics, null);

            var creationResult = await detailsResult.MatchAsync(
                async details => await Training.CreateAsync(
                    TrainingId.Generate(),
                    trainerId,
                    details.Title,
                    details.Description,
                    details.Prerequisites,
                    details.AcquiredSkills,
                    details.Topics,
                    details.IndicativePrice,
                    titleChecker,
                    trainingCounter,
                    trainerStanding,
                    trainerVerification,
                    cancellationToken),
                Result<Training>.FailureAsync);

            return creationResult.Match(
                training =>
                {
                    trainingRepository.Add(training);
                    return Result.Success();
                },
                Result.Failure);
        }
    }
}
