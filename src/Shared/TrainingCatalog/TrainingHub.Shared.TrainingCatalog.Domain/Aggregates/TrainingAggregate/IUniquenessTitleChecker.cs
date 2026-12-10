using TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainingAggregate.ValueObjects;

namespace TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainingAggregate;

/// <summary>
/// Provides a method to check the uniqueness of a title in association with a <see cref="Trainer"/>.
/// </summary>
public interface IUniquenessTitleChecker
{
    /// <summary>
    /// Determines whether the specified title is unique for the given <see cref="Trainer"/> asynchronously.
    /// </summary>
    /// <param name="title">The title to check for uniqueness.</param>
    /// <param name="trainerId">The associated <see cref="TrainerId"/> for which the title's uniqueness is to be checked.</param>
    /// <param name="cancellationToken">
    /// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
    /// </param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result contains <see langword="true"/>
    /// if the title is unique for the specified trainer; otherwise, <see langword="false"/>.
    /// </returns>
    Task<bool> TitleForTrainerExistsAsync(
        TrainingTitle title,
        TrainerId trainerId,
        CancellationToken cancellationToken = default);
}
