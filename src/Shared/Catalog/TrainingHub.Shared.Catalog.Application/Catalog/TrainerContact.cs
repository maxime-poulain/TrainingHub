using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate.ValueObjects;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Catalog.Application.Catalog;

/// <summary>
/// Whether a visitor's message may be carried to a trainer, once for both stacks (ADR 0082,
/// ADR 0153).
/// </summary>
/// <remarks>
/// A message is carried only within what the catalog shows: to a trainer it offers, about a training
/// that trainer offers, and from an address shaped as the domain shapes one. Each refusal is the one
/// the catalog already gives for the same thing elsewhere — a trainer or a training a visitor may not
/// see is not found, and an address is refused by <see cref="Email"/>'s own rule.
/// </remarks>
public static class TrainerContact
{
    /// <summary>
    /// Admits a message, or answers why it cannot be carried.
    /// </summary>
    /// <param name="catalogDetail">The catalog's public reads.</param>
    /// <param name="trainerId">The trainer the message is addressed to.</param>
    /// <param name="trainingId">The training the visitor was reading, if any.</param>
    /// <param name="senderEmailAddress">The address the visitor asks to be answered at.</param>
    /// <param name="cancellationToken">A token to cancel the reads.</param>
    /// <returns>Success, or the refusal.</returns>
    public static async Task<Result> AdmitAsync(
        ICatalogDetailQuery catalogDetail,
        Guid trainerId,
        Guid? trainingId,
        string senderEmailAddress,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(catalogDetail);

        // Offered or invisible, the same predicate the profile answers under: a trainer the catalog
        // will not show a visitor is a trainer that visitor may not write to either (ADR 0062).
        if (await catalogDetail.FindOfferedTrainerAsync(trainerId, cancellationToken) is null)
        {
            return Result.Failure(ErrorCodes.NotFound, $"No offered trainer with id `{trainerId}` could be found.");
        }

        // The address becomes the Reply-To of an email the trainer answers, so it is held to the
        // rule the catalog holds every address to, bound included.
        var addressResult = Email.Create(senderEmailAddress);

        return await addressResult.MatchAsync(
            async _ => trainingId is { } named
                       && (await catalogDetail.FindOfferedAsync(named, cancellationToken))?.TrainerId != trainerId
                ? Result.Failure(ErrorCodes.NotFound,
                    $"Trainer `{trainerId}` offers no training with id `{named}`.")
                : Result.Success(),
            Result.FailureAsync);
    }
}
