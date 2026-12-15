namespace TrainingHub.Shared.Catalog.Application.Factories;

/// <summary>
/// The parts of an indicative price, as a trainer fills them in, before the domain judges them.
/// </summary>
/// <remarks>
/// What <see cref="TrainingDetailsFactory"/> builds a
/// <see cref="Domain.Aggregates.TrainingAggregate.ValueObjects.IndicativePrice"/> from. Both stacks
/// hand it in — the layered service inside its request, a command among its values — so a price is
/// present exactly when one was sent, amount and rate together, and absent means the trainer
/// suggests none.
/// </remarks>
public sealed class IndicativePriceParts
{
    /// <summary>
    /// The suggested amount excluding VAT, in euros.
    /// </summary>
    public required decimal AmountExcludingVat { get; init; }

    /// <summary>
    /// The VAT rate, in percent.
    /// </summary>
    public required int VatRate { get; init; }
}
