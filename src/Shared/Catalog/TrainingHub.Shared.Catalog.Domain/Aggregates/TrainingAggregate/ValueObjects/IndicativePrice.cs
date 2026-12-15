using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;

/// <summary>
/// What a training usually costs, as its trainer suggests it: an amount excluding VAT and the
/// Belgian rate that applies to it.
/// </summary>
/// <remarks>
/// <para>
/// A suggestion, not a price anybody pays. A seat is sold by a session, and the session's price is
/// the only one a participant is charged (ADR 0124). The catalog shows this one so a visitor knows
/// the order of magnitude, and a new session of the training starts from it, then keeps its own
/// (ADR 0125).
/// </para>
/// <para>
/// A type of the Catalog's own rather than the session's <c>Price</c>, because one bounded context
/// never references another (ADR 0109) and each aggregate owns the codes it raises (ADR 0015). The
/// two agree on the rates because the law sets them, not because they share a type.
/// </para>
/// </remarks>
public sealed class IndicativePrice : ValueObject
{
    /// <summary>
    /// The Belgian VAT rates, in percent, an indicative price may carry.
    /// </summary>
    public static readonly IReadOnlyList<int> BelgianVatRates = [0, 6, 12, 21];

    /// <summary>
    /// The highest amount excluding VAT a trainer may suggest, in euros: a guard against a slipped
    /// digit rather than a commercial limit.
    /// </summary>
    public const decimal Ceiling = 100_000m;

    /// <summary>
    /// The suggested amount excluding VAT, in euros, to the cent.
    /// </summary>
    public decimal AmountExcludingVat { get; private init; }

    /// <summary>
    /// The VAT rate that applies, in percent.
    /// </summary>
    public int VatRate { get; private init; }

    /// <summary>
    /// The suggested amount with its VAT, which is what the public catalog shows first. The VAT is
    /// rounded to the cent, half away from zero.
    /// </summary>
    public decimal AmountIncludingVat
        => AmountExcludingVat + decimal.Round(AmountExcludingVat * VatRate / 100m, 2, MidpointRounding.AwayFromZero);

    private IndicativePrice(decimal amountExcludingVat, int vatRate)
    {
        AmountExcludingVat = amountExcludingVat;
        VatRate = vatRate;
    }

    /// <summary>
    /// Builds an <see cref="IndicativePrice"/> from what the trainer typed.
    /// </summary>
    /// <param name="amountExcludingVat">The amount excluding VAT, in euros. Zero suggests a free training.</param>
    /// <param name="vatRate">The VAT rate, in percent.</param>
    /// <returns>
    /// The value, or both refusals at once: an amount that is negative, above <see cref="Ceiling"/>
    /// or finer than the cent, and a rate Belgium does not apply.
    /// </returns>
    public static Result<IndicativePrice> Create(decimal amountExcludingVat, int vatRate)
    {
        var refusals = new ErrorCollection();

        var toTheCent = decimal.Round(amountExcludingVat, 2) == amountExcludingVat;
        if (!toTheCent || amountExcludingVat is < 0m or > Ceiling)
        {
            refusals.Add(TrainingErrorCodes.InvalidIndicativePrice,
                $"An indicative price is an amount from 0 to {Ceiling} euros excluding VAT, to the cent.");
        }

        if (!BelgianVatRates.Contains(vatRate))
        {
            refusals.Add(TrainingErrorCodes.UnknownVatRate,
                $"'{vatRate}' is not a Belgian VAT rate: an indicative price carries 0, 6, 12 or 21 percent.");
        }

        return refusals.ToResult(new IndicativePrice(amountExcludingVat, vatRate));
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
