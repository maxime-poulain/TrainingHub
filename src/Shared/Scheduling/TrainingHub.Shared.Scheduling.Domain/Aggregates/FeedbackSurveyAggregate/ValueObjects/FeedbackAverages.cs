using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate.ValueObjects;

/// <summary>
/// The four averages the trainer and the administration may read of a survey.
/// </summary>
/// <remarks>
/// They exist only once the survey has closed, because the difference between two readings would give away
/// the answer that came in between, and only from <see cref="FewestAnswers"/> answers. They never say how many
/// answers they come from (ADR 0204).
/// </remarks>
public sealed class FeedbackAverages : ValueObject
{
    /// <summary>How many answers an average needs before anybody reads it.</summary>
    public const int FewestAnswers = 5;

    /// <summary>The average given to the content, to one decimal.</summary>
    public decimal Content { get; }

    /// <summary>The average given to the trainer, to one decimal.</summary>
    public decimal Trainer { get; }

    /// <summary>The average given to the organization, to one decimal.</summary>
    public decimal Organization { get; }

    /// <summary>The average given to the recommendation, to one decimal.</summary>
    public decimal Recommendation { get; }

    private FeedbackAverages(decimal content, decimal trainer, decimal organization, decimal recommendation)
    {
        Content = content;
        Trainer = trainer;
        Organization = organization;
        Recommendation = recommendation;
    }

    /// <summary>Reads the averages of a tally, provided they can be shown.</summary>
    /// <param name="tally">The ratings received.</param>
    /// <param name="closesAt">The instant the survey stops accepting answers.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>The averages, or a refusal while the survey is open and when it closed with too few answers.</returns>
    public static Result<FeedbackAverages> Create(FeedbackTally tally, DateTimeOffset closesAt, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(tally);

        if (now < closesAt)
        {
            return Result<FeedbackAverages>.Failure(FeedbackSurveyErrorCodes.StillOpen,
                "The averages can be read once the survey has closed.");
        }

        return tally.AnswerCount < FewestAnswers
            ? Result<FeedbackAverages>.Failure(FeedbackSurveyErrorCodes.TooFewAnswers,
                "Too few answers were received to show averages.")
            : Result<FeedbackAverages>.Success(new FeedbackAverages(
                Average(tally.ContentPoints, tally.AnswerCount),
                Average(tally.TrainerPoints, tally.AnswerCount),
                Average(tally.OrganizationPoints, tally.AnswerCount),
                Average(tally.RecommendationPoints, tally.AnswerCount)));
    }

    private static decimal Average(int points, int answers)
        => Math.Round((decimal)points / answers, 1, MidpointRounding.AwayFromZero);

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Content;
        yield return Trainer;
        yield return Organization;
        yield return Recommendation;
    }
}
