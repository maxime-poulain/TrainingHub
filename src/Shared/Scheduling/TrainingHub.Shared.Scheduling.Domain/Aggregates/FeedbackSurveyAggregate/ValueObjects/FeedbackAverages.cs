using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate.ValueObjects;

/// <summary>
/// The average rating of the trainer and of the training in one survey.
/// </summary>
/// <remarks>
/// They exist from the first answer, while the survey is still open too: the owner wants an answer to count as
/// soon as it is written, and refused a minimum because few participants rate a session (ADR 0220).
/// </remarks>
public sealed class FeedbackAverages : ValueObject
{
    /// <summary>The average rating of the trainer, to one decimal.</summary>
    public decimal Trainer { get; }

    /// <summary>The average rating of the training, to one decimal.</summary>
    public decimal Training { get; }

    private FeedbackAverages(decimal trainer, decimal training)
    {
        Trainer = trainer;
        Training = training;
    }

    /// <summary>Reads the averages of a survey, provided somebody answered.</summary>
    /// <param name="answers">How many answers were given.</param>
    /// <param name="trainerStars">The stars they gave the trainer, added up.</param>
    /// <param name="trainingStars">The stars they gave the training, added up.</param>
    /// <returns>The averages, or a refusal when nobody answered.</returns>
    public static Result<FeedbackAverages> Create(int answers, int trainerStars, int trainingStars) => answers == 0
        ? Result<FeedbackAverages>.Failure(FeedbackSurveyErrorCodes.NoAnswers, "Nobody has answered this survey.")
        : Result<FeedbackAverages>.Success(
            new FeedbackAverages(Average(trainerStars, answers), Average(trainingStars, answers)));

    private static decimal Average(int stars, int answers)
        => Math.Round((decimal)stars / answers, 1, MidpointRounding.AwayFromZero);

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Trainer;
        yield return Training;
    }
}
