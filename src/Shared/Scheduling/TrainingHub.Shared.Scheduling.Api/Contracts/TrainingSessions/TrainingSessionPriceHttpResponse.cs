namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// What a seat in a training session costs, within <see cref="TrainingSessionHttpResponse"/>.
/// </summary>
public sealed class TrainingSessionPriceHttpResponse
{
    /// <summary>The amount excluding VAT, in euros.</summary>
    public required decimal AmountExcludingVat { get; init; }

    /// <summary>The VAT rate, in percent.</summary>
    public required int VatRate { get; init; }

    /// <summary>The VAT on the amount, in euros.</summary>
    public required decimal Vat { get; init; }

    /// <summary>What a participant pays, in euros.</summary>
    public required decimal AmountIncludingVat { get; init; }
}
