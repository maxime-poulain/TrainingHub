using System.Globalization;
using AwesomeAssertions;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Catalog.Domain.Tests.Aggregates.TrainingAggregate.ValueObjects;

/// <summary>
/// Behavior covered for <c>IndicativePrice</c> (ADR 0125).
/// </summary>
public sealed class IndicativePriceTests
{
    /// <summary>
    /// The amount including VAT is the amount excluding it plus the VAT, rounded to the cent half away
    /// from zero.
    /// </summary>
    [Theory]
    [InlineData("450", 21, "544.50")]
    [InlineData("99.99", 21, "120.99")]
    [InlineData("10.10", 6, "10.71")]
    [InlineData("80", 12, "89.60")]
    [InlineData("250", 0, "250")]
    [InlineData("0", 21, "0")]
    public void Create_AnAcceptedPrice_ComputesTheAmountIncludingVat(string amount, int rate, string included)
    {
        // Act
        var price = IndicativePrice.Create(Euros(amount), rate).ShouldBeSuccess();

        // Assert
        price.AmountExcludingVat.Should().Be(Euros(amount));
        price.VatRate.Should().Be(rate);
        price.AmountIncludingVat.Should().Be(Euros(included));
    }

    /// <summary>
    /// A negative amount, one above the ceiling and one finer than the cent are refused.
    /// </summary>
    [Theory]
    [InlineData("-1")]
    [InlineData("100000.01")]
    [InlineData("0.001")]
    public void Create_AnAmountOutOfBounds_IsRefused(string amount)
        => IndicativePrice.Create(Euros(amount), 21).ShouldContainError(TrainingErrorCodes.InvalidIndicativePrice);

    /// <summary>
    /// The ceiling itself is accepted.
    /// </summary>
    [Fact]
    public void Create_TheCeiling_IsAccepted()
        => IndicativePrice.Create(IndicativePrice.Ceiling, 21).ShouldBeSuccess();

    /// <summary>
    /// A rate Belgium does not apply is refused.
    /// </summary>
    [Theory]
    [InlineData(5)]
    [InlineData(20)]
    [InlineData(100)]
    public void Create_ARateBelgiumDoesNotApply_IsRefused(int rate)
        => IndicativePrice.Create(100m, rate).ShouldContainError(TrainingErrorCodes.UnknownVatRate);

    /// <summary>
    /// Both refusals are reported together, so the trainer fixes the form once.
    /// </summary>
    [Fact]
    public void Create_ABadAmountAndABadRate_ReportsBoth()
        => IndicativePrice.Create(-5m, 7).ShouldBeFailure()
            .Select(error => error.ErrorCode)
            .Should().BeEquivalentTo([TrainingErrorCodes.InvalidIndicativePrice, TrainingErrorCodes.UnknownVatRate]);

    /// <summary>
    /// Two prices are equal when their amount and their rate are.
    /// </summary>
    [Fact]
    public void Equality_ComparesTheAmountAndTheRate()
    {
        var price = IndicativePrice.Create(450m, 21).ShouldBeSuccess();

        price.Should().Be(IndicativePrice.Create(450.00m, 21).ShouldBeSuccess());
        price.Should().NotBe(IndicativePrice.Create(450m, 6).ShouldBeSuccess());
    }

    private static decimal Euros(string amount) => decimal.Parse(amount, CultureInfo.InvariantCulture);
}
