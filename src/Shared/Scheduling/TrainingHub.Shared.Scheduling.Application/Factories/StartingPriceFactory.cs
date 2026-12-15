using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Factories;

/// <summary>
/// The price a new session starts from: the one its training suggests, judged by the session's
/// own rules, once for both stacks (ADR 0125).
/// </summary>
/// <remarks>
/// The Catalog's answer is plain numbers, and this context decides whether they make a
/// <see cref="Price"/>. They always do while the two contexts agree on the rates and the bounds; a
/// suggestion the session would refuse is no suggestion, rather than a session that cannot be
/// created, because a draft promises nothing and its trainer sets a price before publishing anyway.
/// </remarks>
public static class StartingPriceFactory
{
    /// <summary>
    /// Asks the Catalog what the training suggests and turns the answer into a session's price.
    /// </summary>
    /// <param name="indicativePriceQuery">The Catalog's answer to what a training usually costs.</param>
    /// <param name="trainingId">The training the new session delivers.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The price to start from, or <see langword="null"/> when there is none to take.</returns>
    public static async Task<Price?> FromTheTrainingAsync(
        ITrainingIndicativePriceQuery indicativePriceQuery,
        Guid trainingId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(indicativePriceQuery);

        var suggested = await indicativePriceQuery.FindIndicativePriceAsync(trainingId, cancellationToken);
        if (suggested is null)
        {
            return null;
        }

        Price? startingPrice = null;
        Price.Create(suggested.AmountExcludingVat, suggested.VatRate).Switch(price => startingPrice = price, _ => { });

        return startingPrice;
    }
}
