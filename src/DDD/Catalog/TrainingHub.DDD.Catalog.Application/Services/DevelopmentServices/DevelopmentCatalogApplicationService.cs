using TrainingHub.Shared;
using TrainingHub.Shared.Catalog.Application.Development;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.DDD.Catalog.Application.Services.DevelopmentServices;

/// <summary>
/// The development use cases of the layered stack (ADR 0219).
/// </summary>
public interface IDevelopmentCatalogApplicationService
{
    /// <summary>
    /// Adds made-up trainers, each with one to four trainings.
    /// </summary>
    /// <param name="request">How many of them.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>Success, or what the domain refused.</returns>
    Task<Result> GenerateAsync(DevelopmentCatalogGenerationRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Runs the development use cases of the layered stack.
/// </summary>
public sealed class DevelopmentCatalogApplicationService(
    IGeneratedTrainerSource source,
    IDevelopmentAccounts accounts,
    ITrainerRepository trainerRepository,
    ITrainingRepository trainingRepository,
    IUniquenessTitleChecker titleChecker,
    ITrainingCounter trainingCounter,
    ITrainerStanding trainerStanding,
    ITrainerVerification trainerVerification,
    IUnitOfWork unitOfWork)
    : IDevelopmentCatalogApplicationService
{
    /// <inheritdoc />
    public Task<Result> GenerateAsync(DevelopmentCatalogGenerationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return DevelopmentCatalogGeneration.AddAsync(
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
}
