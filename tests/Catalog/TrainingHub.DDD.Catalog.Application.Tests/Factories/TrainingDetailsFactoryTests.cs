using AwesomeAssertions;
using TrainingHub.Shared.Catalog.Application.Factories;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDD.Catalog.Application.Tests.Factories;

/// <summary>
/// Turning primitives into value objects — including resolving topic names against
/// the closed set the domain owns — is the application layer's job, so this is where
/// the accumulation of validation errors is covered.
/// </summary>
public sealed class TrainingDetailsFactoryTests
{
    /// <summary>
    /// Create, valid input, returns the value objects.
    /// </summary>
    [Fact]
    public void Create_ValidInput_ReturnsTheValueObjects()
    {
        var result = TrainingDetailsFactory.Create(
            "Valid Training Title",
            "A valid training description for testing purposes",
            "Basic programming knowledge required",
            "Advanced design patterns mastery",
            ["Programming", "Design"],
            null);

        var details = result.ShouldBeSuccess();
        details.Title.Value.Should().Be("Valid Training Title");
        details.Topics.Should().HaveCount(2);
        details.Topics.Should().Contain(Topic.Programming);
        details.Topics.Should().Contain(Topic.Design);
    }

    /// <summary>
    /// Create, invalid title, returns failure.
    /// </summary>
    [Fact]
    public void Create_InvalidTitle_ReturnsFailure()
    {
        var result = TrainingDetailsFactory.Create(
            "ab", "A valid description", "Valid prerequisites", "Valid skills", ["Programming"], null);

        result.ShouldBeFailure();
    }

    /// <summary>
    /// Create, several invalid inputs, reports them all at once.
    /// </summary>
    [Fact]
    public void Create_SeveralInvalidInputs_ReportsThemAllAtOnce()
    {
        var tooLong = new string('x', 501);
        var result = TrainingDetailsFactory.Create("ab", tooLong, tooLong, tooLong, ["Programming"], null);

        var errors = result.ShouldBeFailure();
        errors.Should().HaveCountGreaterThanOrEqualTo(4);
    }

    /// <summary>
    /// Create, absent or blank text, means there is none, and whether the training may do without it
    /// is left to the aggregate (ADR 0226).
    /// </summary>
    /// <param name="text">The text sent for the description, the prerequisites and the acquired skills.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_AbsentOrBlankText_IsNoText(string? text)
    {
        var details = TrainingDetailsFactory.Create("Docker basics", text, text, text, [], null).ShouldBeSuccess();

        details.Title.Value.Should().Be("Docker basics");
        details.Description.Should().BeNull();
        details.Prerequisites.Should().BeNull();
        details.AcquiredSkills.Should().BeNull();
        details.Topics.Should().BeEmpty();
    }

    /// <summary>
    /// Create, unknown topic, returns invalid topic failure.
    /// </summary>
    [Fact]
    public void Create_UnknownTopic_ReturnsInvalidTopicFailure()
    {
        var result = TrainingDetailsFactory.Create(
            "Valid Training Title",
            "A valid training description for testing purposes",
            "Basic programming knowledge required",
            "Advanced design patterns mastery",
            ["Underwater Basket Weaving"],
            null);

        var errors = result.ShouldBeFailure();
        errors.Should().Contain(e => e.ErrorCode == TrainingErrorCodes.InvalidTopic);
    }

    /// <summary>
    /// Create, unknown topic, is a validation error not an exception.
    /// </summary>
    [Fact]
    public void Create_UnknownTopic_IsAValidationErrorNotAnException()
    {
        // The closed set of topics belongs to the domain, but an unknown name is
        // user input like any other — it must never surface as an exception.
        var act = () => TrainingDetailsFactory.Create(
            "Valid Training Title", "A valid description", "Valid prerequisites", "Valid skills",
            ["Not A Real Topic"], null);

        act.Should().NotThrow();
    }

    /// <summary>
    /// Create, null topic names, throws argument null exception.
    /// </summary>
    [Fact]
    public void Create_NullTopicNames_ThrowsArgumentNullException()
    {
        var act = () => TrainingDetailsFactory.Create(
            "Valid Training Title", "A valid description", "Valid prerequisites", "Valid skills", null!, null);

        act.Should().Throw<ArgumentNullException>();
    }

    /// <summary>
    /// Create, no price sent, suggests none.
    /// </summary>
    [Fact]
    public void Create_NoPriceSent_SuggestsNone()
        => ValidDetails(null).ShouldBeSuccess().IndicativePrice.Should().BeNull();

    /// <summary>
    /// Create, a price sent, becomes the indicative price.
    /// </summary>
    [Fact]
    public void Create_APriceSent_BecomesTheIndicativePrice()
    {
        var details = ValidDetails(new IndicativePriceParts { AmountExcludingVat = 450m, VatRate = 21 }).ShouldBeSuccess();

        details.IndicativePrice!.AmountExcludingVat.Should().Be(450m);
        details.IndicativePrice.AmountIncludingVat.Should().Be(544.50m);
    }

    /// <summary>
    /// Create, a refused price, is reported with the other refusals.
    /// </summary>
    [Fact]
    public void Create_ARefusedPrice_IsReportedWithTheOtherRefusals()
    {
        var result = TrainingDetailsFactory.Create(
            "ab", "A valid description", "Valid prerequisites", "Valid skills", ["Programming"],
            new IndicativePriceParts { AmountExcludingVat = -10m, VatRate = 19 });

        result.ShouldBeFailure().Select(error => error.ErrorCode).Should().Contain(
            [TrainingErrorCodes.InvalidTitle, TrainingErrorCodes.InvalidIndicativePrice, TrainingErrorCodes.UnknownVatRate]);
    }

    private static Result<TrainingDetails> ValidDetails(IndicativePriceParts? indicativePrice)
        => TrainingDetailsFactory.Create(
            "Valid Training Title",
            "A valid training description for testing purposes",
            "Basic programming knowledge required",
            "Advanced design patterns mastery",
            ["Programming"],
            indicativePrice);
}
