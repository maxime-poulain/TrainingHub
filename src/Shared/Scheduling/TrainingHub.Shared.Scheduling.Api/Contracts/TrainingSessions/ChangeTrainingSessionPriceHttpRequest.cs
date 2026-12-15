using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// The body of <c>PUT /TrainingSession/{trainingSessionId}/price</c>.
/// </summary>
/// <remarks>
/// Nullable so that a missing value is refused by <c>[Required]</c> rather than read as zero, which
/// would be a free session; whether the amount and the rate are acceptable is the domain's to say.
/// </remarks>
public sealed class ChangeTrainingSessionPriceHttpRequest
{
    /// <summary>The amount excluding VAT, in euros, to the cent.</summary>
    [Required]
    public decimal? AmountExcludingVat { get; init; }

    /// <summary>The VAT rate, in percent: 0, 6, 12 or 21.</summary>
    [Required]
    public int? VatRate { get; init; }
}
