using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;

/// <summary>
/// What anybody reads of the ratings a trainer or a training received: their average, and the range their
/// number falls in.
/// </summary>
/// <remarks>
/// It exists from the first rating. The owner refused a minimum, because few participants rate a session
/// (ADR 0220). Until then there is nothing to read, which is never an average of zero.
/// </remarks>
public sealed class PublicRating : ValueObject
{
    /// <summary>The average, out of 5, to one decimal.</summary>
    public decimal Average { get; }

    /// <summary>The range the number of ratings falls in.</summary>
    public RatingRange Range { get; }

    private PublicRating(decimal average, RatingRange range)
    {
        Average = average;
        Range = range;
    }

    /// <summary>Reads the ratings of one subject, provided somebody rated it.</summary>
    /// <param name="ratings">How many ratings were given.</param>
    /// <param name="stars">Their stars, added up.</param>
    /// <returns>The rating, or a refusal when nobody rated the subject.</returns>
    public static Result<PublicRating> Create(int ratings, int stars) => ratings == 0
        ? Result<PublicRating>.Failure(FeedbackAnswerErrorCodes.NotRated, "Nobody has rated this yet.")
        : Result<PublicRating>.Success(new PublicRating(SubjectReview.AverageOf(stars, ratings), RatingRange.Of(ratings)));

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Average;
        yield return Range;
    }
}
