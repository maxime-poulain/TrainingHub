using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.FeedbackAnswerAggregate;

/// <summary>
/// What anybody reads of the ratings of a trainer or a training: an average from the first one, and a range instead of
/// their number (ADR 0223).
/// </summary>
public sealed class PublicRatingTests
{
    /// <summary>AC-ENR-113. The range moves at 5, 20 and 100 ratings, and never says how many there are.</summary>
    /// <param name="ratings">How many ratings were given.</param>
    /// <param name="range">The range they fall in.</param>
    [Theory]
    [InlineData(1, "FewerThanFive")]
    [InlineData(4, "FewerThanFive")]
    [InlineData(5, "FiveOrMore")]
    [InlineData(19, "FiveOrMore")]
    [InlineData(20, "TwentyOrMore")]
    [InlineData(99, "TwentyOrMore")]
    [InlineData(100, "HundredOrMore")]
    [InlineData(2_000, "HundredOrMore")]
    public void Create_ForSomeRatings_TellsTheRangeTheyFallIn(int ratings, string range)
        => PublicRating.Create(ratings, ratings * 4).ShouldBeSuccess().Range.Name.Should().Be(range);

    /// <summary>The average has one decimal, a half rounded up, as the trainer reads it for a session.</summary>
    /// <param name="ratings">How many ratings were given.</param>
    /// <param name="stars">Their stars, added up.</param>
    /// <param name="tenths">What everybody reads, in tenths of a star.</param>
    [Theory]
    [InlineData(1, 1, 10)]
    [InlineData(20, 85, 43)]
    [InlineData(3, 14, 47)]
    public void Create_ForSomeRatings_AveragesThemToOneDecimal(int ratings, int stars, int tenths)
        => PublicRating.Create(ratings, stars).ShouldBeSuccess().Average.Should().Be(tenths / 10m);

    /// <summary>AC-ENR-112. Without a rating there is nothing to read, rather than an average of zero.</summary>
    [Fact]
    public void Create_WithoutARating_IsRefused()
        => PublicRating.Create(0, 0).ShouldContainError(FeedbackAnswerErrorCodes.NotRated);

    /// <summary>Two ratings that read the same are the same, however many answers stand behind each.</summary>
    [Fact]
    public void TwoRatings_ThatReadTheSame_AreEqual()
    {
        var rating = PublicRating.Create(5, 20).ShouldBeSuccess();

        PublicRating.Create(10, 40).ShouldBeSuccess().Should().Be(rating);
        PublicRating.Create(4, 16).ShouldBeSuccess().Should().NotBe(rating, "the range differs");
        PublicRating.Create(5, 25).ShouldBeSuccess().Should().NotBe(rating, "the average differs");
    }
}
