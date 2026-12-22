using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate.ValueObjects;

/// <summary>What a participant gives one theme, from 1, very poor, to 5, very good.</summary>
public sealed class FeedbackRating : ValueObject
{
    /// <summary>The lowest rating.</summary>
    public const int Lowest = 1;

    /// <summary>The highest rating.</summary>
    public const int Highest = 5;

    /// <summary>The rating given.</summary>
    public int Value { get; }

    private FeedbackRating(int value) => Value = value;

    /// <summary>Accepts the inclusive scale from 1 to 5.</summary>
    public static Result<FeedbackRating> Create(int value) => value is >= Lowest and <= Highest
        ? Result<FeedbackRating>.Success(new FeedbackRating(value))
        : Result<FeedbackRating>.Failure(FeedbackSurveyErrorCodes.InvalidRating, "Give each theme a rating from 1 to 5.");

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }
}
