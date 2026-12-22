using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate.ValueObjects;

/// <summary>
/// One participant's opinion: a rating for each of the four themes and nothing else.
/// </summary>
/// <remarks>
/// It names no enrollment, no account and no instant, and no text can be added to it. It is never stored: a
/// <see cref="FeedbackTally"/> absorbs it (ADR 0204).
/// </remarks>
public sealed class FeedbackAnswer : ValueObject
{
    /// <summary>What was taught.</summary>
    public FeedbackRating Content { get; }

    /// <summary>How the trainer taught it.</summary>
    public FeedbackRating Trainer { get; }

    /// <summary>How the session was organized.</summary>
    public FeedbackRating Organization { get; }

    /// <summary>How willingly the participant would recommend it.</summary>
    public FeedbackRating Recommendation { get; }

    private FeedbackAnswer(
        FeedbackRating content, FeedbackRating trainer, FeedbackRating organization, FeedbackRating recommendation)
    {
        Content = content;
        Trainer = trainer;
        Organization = organization;
        Recommendation = recommendation;
    }

    /// <summary>Builds an answer from its four ratings, each of them required.</summary>
    public static Result<FeedbackAnswer> Create(int content, int trainer, int organization, int recommendation)
        => FeedbackRating.Create(content).Bind(ofContent =>
            FeedbackRating.Create(trainer).Bind(ofTrainer =>
                FeedbackRating.Create(organization).Bind(ofOrganization =>
                    FeedbackRating.Create(recommendation).Bind(ofRecommendation =>
                        Result<FeedbackAnswer>.Success(
                            new FeedbackAnswer(ofContent, ofTrainer, ofOrganization, ofRecommendation))))));

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Content;
        yield return Trainer;
        yield return Organization;
        yield return Recommendation;
    }
}
