using TrainingHub.Shared.Catalog.Api.Contracts.Trainings;
using TrainingHub.Shared.Catalog.Application.Factories;

namespace TrainingHub.Shared.Catalog.Api.Contracts.Mappings;

/// <summary>
/// What both stacks read the same way out of a suggested price (ADR 0125).
/// </summary>
/// <remarks>
/// Creation and edition carry it in both hosts, four mappings in all, and an absent price must mean
/// the same thing in each: no suggestion, rather than a free training.
/// </remarks>
public static class IndicativePriceMappings
{
    /// <summary>
    /// Reads the suggested price into the parts the application layer judges.
    /// </summary>
    /// <param name="indicativePrice">The price as it was bound, or <see langword="null"/>.</param>
    /// <returns>The parts, or <see langword="null"/> when the trainer suggested no price.</returns>
    public static IndicativePriceParts? ToParts(this IndicativePriceHttpRequest? indicativePrice)
        => indicativePrice is null
            ? null
            : new IndicativePriceParts
            {
                // Required by the contract, so model validation has already refused a missing one.
                AmountExcludingVat = indicativePrice.AmountExcludingVat.GetValueOrDefault(),
                VatRate = indicativePrice.VatRate.GetValueOrDefault()
            };
}
