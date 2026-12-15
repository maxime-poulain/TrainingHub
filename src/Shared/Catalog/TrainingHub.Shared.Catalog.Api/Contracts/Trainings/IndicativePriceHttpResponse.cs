namespace TrainingHub.Shared.Catalog.Api.Contracts.Trainings;

/// <summary>
/// The price a trainer suggests for a training, as the trainer and the public catalog read it.
/// </summary>
/// <remarks>
/// A suggestion: what a participant pays is the price of the session they join (ADR 0124). The
/// amount including VAT is computed by the server, so no client rounds it a second time (ADR 0125).
/// </remarks>
public sealed class IndicativePriceHttpResponse
{
    /// <summary>The suggested amount excluding VAT, in euros.</summary>
    public required decimal AmountExcludingVat { get; init; }

    /// <summary>The VAT rate, in percent.</summary>
    public required int VatRate { get; init; }

    /// <summary>The suggested amount including VAT, in euros.</summary>
    public required decimal AmountIncludingVat { get; init; }
}
