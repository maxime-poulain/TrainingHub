namespace TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;

/// <summary>The average of the ratings, with the range their number falls in.</summary>
public sealed class PublicRatingHttpResponse
{
    /// <summary>The average, out of 5, to one decimal.</summary>
    public required decimal Average { get; init; }

    /// <summary>
    /// How many ratings it stands on: <c>FewerThanFive</c>, <c>FiveOrMore</c>, <c>TwentyOrMore</c> or
    /// <c>HundredOrMore</c>. The exact number is not told.
    /// </summary>
    public required string Range { get; init; }
}
