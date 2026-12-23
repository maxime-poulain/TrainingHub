using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// What a seat in a session costs, in euros: an amount excluding VAT and the Belgian rate that
/// applies to it.
/// </summary>
/// <remarks>
/// <para>
/// The price is the session's, not the training's: what a participant buys is a seat on given occurrences,
/// in a given place, and that is what varies with the season or the venue (ADR 0124). One price
/// covers the whole session, on site or remote.
/// </para>
/// <para>
/// Stored excluding VAT, with the rate, because that is what an invoice states and what keeps every
/// amount derived from it consistent. The VAT and the amount including it are computed, rounded to
/// the cent half away from zero. A price of zero is a free session. The rate is one of the four
/// Belgian ones, zero covering a training exempt from VAT.
/// </para>
/// </remarks>
public sealed class Price : ValueObject
{
    /// <summary>
    /// The rates a price may carry, in percent: the four Belgian VAT rates.
    /// </summary>
    public static readonly IReadOnlyList<int> VatRates = [0, 6, 12, 21];

    /// <summary>
    /// The highest amount excluding VAT a session may cost. A ceiling against a typing error, not a
    /// commercial rule.
    /// </summary>
    public const decimal Maximum = 100_000m;

    /// <summary>
    /// The amount excluding VAT, in euros, to the cent.
    /// </summary>
    public decimal AmountExcludingVat { get; private init; }

    /// <summary>
    /// The VAT rate, in percent.
    /// </summary>
    public int VatRate { get; private init; }

    /// <summary>
    /// The VAT owed on the amount, rounded to the cent.
    /// </summary>
    public decimal Vat => Math.Round(AmountExcludingVat * VatRate / 100m, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// What the participant pays: the amount excluding VAT and the VAT on it.
    /// </summary>
    public decimal AmountIncludingVat => AmountExcludingVat + Vat;

    /// <summary>
    /// Whether the session is free, so that nothing is ever owed back for it (FIN-02).
    /// </summary>
    public bool IsFree => AmountExcludingVat == 0m;

    private Price(decimal amountExcludingVat, int vatRate)
    {
        AmountExcludingVat = amountExcludingVat;
        VatRate = vatRate;
    }

    /// <summary>
    /// Builds a price from an amount excluding VAT and a rate.
    /// </summary>
    /// <param name="amountExcludingVat">The amount excluding VAT, in euros.</param>
    /// <param name="vatRate">The VAT rate, in percent.</param>
    /// <returns>
    /// The price, or every refusal: an amount below zero, above <see cref="Maximum"/> or finer than
    /// the cent, and a rate that is not a Belgian one.
    /// </returns>
    public static Result<Price> Create(decimal amountExcludingVat, int vatRate)
    {
        var errors = new ErrorCollection();

        if (amountExcludingVat < 0m || amountExcludingVat > Maximum || decimal.Round(amountExcludingVat, 2) != amountExcludingVat)
        {
            errors.Add(TrainingSessionErrorCodes.InvalidPrice,
                $"A price is an amount from 0 to {Maximum} euros excluding VAT, to the cent.");
        }

        if (!VatRates.Contains(vatRate))
        {
            errors.Add(TrainingSessionErrorCodes.UnknownVatRate,
                $"'{vatRate}' is not a VAT rate: a price carries 0, 6, 12 or 21 percent.");
        }

        return errors.ToResult(new Price(decimal.Round(amountExcludingVat, 2), vatRate));
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return AmountExcludingVat;
        yield return VatRate;
    }
}
