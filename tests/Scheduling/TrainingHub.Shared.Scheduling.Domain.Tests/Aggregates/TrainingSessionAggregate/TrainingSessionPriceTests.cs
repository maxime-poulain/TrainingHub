using System.Globalization;
using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Behavior covered for what a seat in a <c>TrainingSession</c> costs (ADR 0124).
/// </summary>
public sealed class TrainingSessionPriceTests
{
    /// <summary>
    /// A price computes its VAT and the amount including it, rounded to the cent half away from zero.
    /// </summary>
    [Theory]
    [InlineData("450", 21, "94.50", "544.50")]
    [InlineData("99.99", 21, "21.00", "120.99")]
    [InlineData("10.10", 6, "0.61", "10.71")]
    [InlineData("250", 0, "0", "250")]
    [InlineData("0", 21, "0", "0")]
    public void Price_ComputesItsVat_ToTheCent(string amount, int rate, string vat, string total)
    {
        var price = Price.Create(Euros(amount), rate).ShouldBeSuccess();

        price.Vat.Should().Be(Euros(vat));
        price.AmountIncludingVat.Should().Be(Euros(total));
    }

    /// <summary>
    /// FIN-02. Zero is a free session at any rate, and a single cent is not.
    /// </summary>
    [Theory]
    [InlineData("0", 0, true)]
    [InlineData("0", 21, true)]
    [InlineData("0.01", 21, false)]
    [InlineData("250", 0, false)]
    public void Price_IsFree_OnlyAtZero(string amount, int rate, bool free)
        => Price.Create(Euros(amount), rate).ShouldBeSuccess().IsFree.Should().Be(free);

    /// <summary>
    /// An amount below zero, above the ceiling or finer than the cent is refused.
    /// </summary>
    [Theory]
    [InlineData("-0.01")]
    [InlineData("100000.01")]
    [InlineData("12.345")]
    public void Price_AnAmountOutOfBoundsOrFinerThanTheCent_IsRefused(string amount)
        => Price.Create(Euros(amount), 21).ShouldContainError(TrainingSessionErrorCodes.InvalidPrice);

    /// <summary>
    /// Only the four Belgian rates are accepted.
    /// </summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(6, true)]
    [InlineData(12, true)]
    [InlineData(21, true)]
    [InlineData(20, false)]
    [InlineData(-6, false)]
    public void Price_AcceptsTheBelgianRatesAlone(int rate, bool accepted)
    {
        var priceResult = Price.Create(100m, rate);

        if (accepted)
        {
            priceResult.ShouldBeSuccess().VatRate.Should().Be(rate);
        }
        else
        {
            priceResult.ShouldContainError(TrainingSessionErrorCodes.UnknownVatRate);
        }
    }

    /// <summary>
    /// A bad amount and a bad rate are refused together.
    /// </summary>
    [Fact]
    public void Price_ABadAmountAndABadRate_AreRefusedTogether()
        => Price.Create(-1m, 19).ShouldBeFailure().Select(error => error.ErrorCode).Should().BeEquivalentTo(
            [TrainingSessionErrorCodes.InvalidPrice, TrainingSessionErrorCodes.UnknownVatRate]);

    /// <summary>
    /// A draft without a price is not published.
    /// </summary>
    [Fact]
    public void Publish_ADraftWithoutAPrice_IsRefused()
    {
        var (session, calendar) = Sessions.Draft();
        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 30), Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Onsite(), Moments.Now).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(Moments.OpenEnrollment(), Moments.Now).ShouldBeSuccess();
        session.ChangeMinimumParticipants(MinimumParticipants.Create(2).ShouldBeSuccess()).ShouldBeSuccess();

        session.PublishOnOffer(calendar, Moments.Now).ShouldBeFailure()
            .Select(error => error.ErrorCode).Should().Equal(TrainingSessionErrorCodes.NoPrice);
    }

    /// <summary>
    /// A published session nobody joined changes its price; the first enrollment freezes it.
    /// </summary>
    [Fact]
    public void ChangePrice_ChangesUntilTheFirstEnrollment_ThenIsFrozen()
    {
        var (session, _) = Sessions.Published();
        var cheaper = Price.Create(390m, 21).ShouldBeSuccess();

        session.ChangePrice(cheaper).ShouldBeSuccess();
        session.Price.Should().Be(cheaper);

        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        session.ReleaseSeat(DeliveryChoice.Onsite, [], Moments.Now).ShouldBeSuccess();

        session.ChangePrice(Prices.Standard).ShouldContainError(TrainingSessionErrorCodes.PriceFrozen);
        session.Price.Should().Be(cheaper, "somebody was sold a seat at that price, even if they left");
    }

    private static decimal Euros(string amount) => decimal.Parse(amount, CultureInfo.InvariantCulture);
}
