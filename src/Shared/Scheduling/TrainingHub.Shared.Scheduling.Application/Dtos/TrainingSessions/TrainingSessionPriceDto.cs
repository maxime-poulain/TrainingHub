namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// What a seat in a training session costs, as its trainer reads it.
/// </summary>
/// <remarks>
/// Stored excluding VAT with its rate; the VAT and the amount including it are the domain's
/// computation, read here so that no client computes them a second time.
/// </remarks>
public sealed class TrainingSessionPriceDto
{
    /// <summary>
    /// The amount excluding VAT, in euros.
    /// </summary>
    public decimal AmountExcludingVat { get; init; }

    /// <summary>
    /// The VAT rate, in percent.
    /// </summary>
    public int VatRate { get; init; }

    /// <summary>
    /// The VAT on the amount, in euros.
    /// </summary>
    public decimal Vat { get; init; }

    /// <summary>
    /// What a participant pays, in euros.
    /// </summary>
    public decimal AmountIncludingVat { get; init; }
}
