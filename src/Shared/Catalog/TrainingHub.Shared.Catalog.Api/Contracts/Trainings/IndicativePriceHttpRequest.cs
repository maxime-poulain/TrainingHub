using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Catalog.Api.Contracts.Trainings;

/// <summary>
/// The price a trainer suggests for a training, inside the body of <c>POST /Training</c> and
/// <c>PUT /Training/{trainingId}</c>.
/// </summary>
/// <remarks>
/// Sent whole or not at all: leaving it out suggests no price. Both parts are nullable so that a
/// missing one is refused by <c>[Required]</c> rather than read as zero, which would suggest a free
/// training; whether the amount and the rate are acceptable is the domain's to say (ADR 0125).
/// </remarks>
public sealed class IndicativePriceHttpRequest
{
    /// <summary>The suggested amount excluding VAT, in euros, to the cent.</summary>
    [Required]
    public decimal? AmountExcludingVat { get; init; }

    /// <summary>The VAT rate, in percent: 0, 6, 12 or 21.</summary>
    [Required]
    public int? VatRate { get; init; }
}
