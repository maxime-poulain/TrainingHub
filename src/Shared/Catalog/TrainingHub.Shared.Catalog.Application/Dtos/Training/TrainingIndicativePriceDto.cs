namespace TrainingHub.Shared.Catalog.Application.Dtos.Training;

/// <summary>
/// What a training usually costs, as its trainer suggests it.
/// </summary>
/// <remarks>
/// Stored excluding VAT with its rate; the amount including VAT is the domain's computation, read
/// here so that no client computes it a second time. A suggestion: what a participant pays is the
/// price of the session they join (ADR 0124, ADR 0125).
/// </remarks>
public sealed class TrainingIndicativePriceDto
{
    /// <summary>
    /// The suggested amount excluding VAT, in euros.
    /// </summary>
    public decimal AmountExcludingVat { get; init; }

    /// <summary>
    /// The VAT rate, in percent.
    /// </summary>
    public int VatRate { get; init; }

    /// <summary>
    /// The suggested amount including VAT, in euros.
    /// </summary>
    public decimal AmountIncludingVat { get; init; }
}
