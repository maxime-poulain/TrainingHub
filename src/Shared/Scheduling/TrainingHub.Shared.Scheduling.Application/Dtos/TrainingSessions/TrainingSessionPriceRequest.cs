namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// What the layered stack's application service accepts to set a training session's price.
/// </summary>
public sealed class TrainingSessionPriceRequest
{
    /// <summary>
    /// The amount excluding VAT, in euros.
    /// </summary>
    public decimal AmountExcludingVat { get; init; }

    /// <summary>
    /// The VAT rate, in percent: 0, 6, 12 or 21.
    /// </summary>
    public int VatRate { get; init; }
}
