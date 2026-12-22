using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate.ValueObjects;

/// <summary>
/// The ratings a survey received, added up theme by theme.
/// </summary>
/// <remarks>
/// It keeps the four totals and how many answers they come from, which is all an average needs. No
/// answer is kept beside them (ADR 0204). Read it through <see cref="FeedbackAverages"/>,
/// which says when its averages can be shown.
/// </remarks>
public sealed class FeedbackTally : ValueObject
{
    /// <summary>How many answers were added.</summary>
    public int AnswerCount { get; }

    /// <summary>The points given to the content.</summary>
    public int ContentPoints { get; }

    /// <summary>The points given to the trainer.</summary>
    public int TrainerPoints { get; }

    /// <summary>The points given to the organization.</summary>
    public int OrganizationPoints { get; }

    /// <summary>The points given to the recommendation.</summary>
    public int RecommendationPoints { get; }

    /// <summary>The tally of a survey nobody has answered.</summary>
    public static readonly FeedbackTally Empty = new(0, 0, 0, 0, 0);

    private FeedbackTally(int answerCount, int contentPoints, int trainerPoints, int organizationPoints, int recommendationPoints)
    {
        AnswerCount = answerCount;
        ContentPoints = contentPoints;
        TrainerPoints = trainerPoints;
        OrganizationPoints = organizationPoints;
        RecommendationPoints = recommendationPoints;
    }

    /// <summary>Rebuilds a tally, provided every total can come from that many answers.</summary>
    /// <param name="answerCount">How many answers were added.</param>
    /// <param name="contentPoints">The points given to the content.</param>
    /// <param name="trainerPoints">The points given to the trainer.</param>
    /// <param name="organizationPoints">The points given to the organization.</param>
    /// <param name="recommendationPoints">The points given to the recommendation.</param>
    /// <returns>The tally, or a refusal when the totals and the count disagree.</returns>
    public static Result<FeedbackTally> Create(
        int answerCount, int contentPoints, int trainerPoints, int organizationPoints, int recommendationPoints)
        => answerCount >= 0 && new[] { contentPoints, trainerPoints, organizationPoints, recommendationPoints }.All(points =>
                points >= answerCount * FeedbackRating.Lowest && points <= answerCount * FeedbackRating.Highest)
            ? Result<FeedbackTally>.Success(
                new FeedbackTally(answerCount, contentPoints, trainerPoints, organizationPoints, recommendationPoints))
            : Result<FeedbackTally>.Failure(FeedbackSurveyErrorCodes.InvalidTally,
                "The totals must come from ratings between 1 and 5.");

    /// <summary>The tally with one more answer in it.</summary>
    public FeedbackTally With(FeedbackAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return new FeedbackTally(
            AnswerCount + 1,
            ContentPoints + answer.Content.Value,
            TrainerPoints + answer.Trainer.Value,
            OrganizationPoints + answer.Organization.Value,
            RecommendationPoints + answer.Recommendation.Value);
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return AnswerCount;
        yield return ContentPoints;
        yield return TrainerPoints;
        yield return OrganizationPoints;
        yield return RecommendationPoints;
    }
}
