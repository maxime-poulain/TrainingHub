using TrainingHub.Shared;
using TrainingHub.Shared.Catalog.Application.Development;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;

namespace TrainingHub.DDDWithCqrs.Catalog.Application.Features.Development.GenerateCatalog;

/// <summary>
/// Asks that made-up trainers be added to a development database.
/// </summary>
public sealed class GenerateDevelopmentCatalogCommand : ICommand<Result>
{
    /// <summary>
    /// How many trainers to add.
    /// </summary>
    public int Trainers { get; init; }
}

/// <summary>
/// Runs <see cref="GenerateDevelopmentCatalogCommand"/>.
/// </summary>
public sealed class GenerateDevelopmentCatalogCommandHandler(
    IGeneratedTrainerSource source,
    IDevelopmentAccounts accounts,
    ITrainerRepository trainerRepository,
    ITrainingRepository trainingRepository,
    IUniquenessTitleChecker titleChecker,
    ITrainingCounter trainingCounter,
    ITrainerStanding trainerStanding,
    ITrainerVerification trainerVerification,
    IUnitOfWork unitOfWork)
    : ICommandHandler<GenerateDevelopmentCatalogCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    public async ValueTask<Result> Handle(
        GenerateDevelopmentCatalogCommand request,
        CancellationToken cancellationToken) =>
        await DevelopmentCatalogGeneration.AddAsync(
            request.Trainers,
            source,
            accounts,
            trainerRepository,
            trainingRepository,
            titleChecker,
            trainingCounter,
            trainerStanding,
            trainerVerification,
            unitOfWork,
            cancellationToken);
}
