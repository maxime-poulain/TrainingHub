using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;

/// <summary>
/// What a participant says of one subject, the trainer or the training: from 1 to 5 stars, and a comment
/// if they wish.
/// </summary>
/// <remarks>
/// There is no zero, so a missing rating can never pass for the lowest one. The two scalars are stored
/// flat and EF Core binds this constructor, so it holds the same bounds as the factory (ADR 0193).
/// </remarks>
public sealed class SubjectReview : ValueObject
{
    /// <summary>The fewest stars.</summary>
    public const int FewestStars = 1;

    /// <summary>The most stars.</summary>
    public const int MostStars = 5;

    /// <summary>The longest comment, in characters.</summary>
    public const int LongestComment = 1000;

    /// <summary>The stars given.</summary>
    public int Stars { get; }

    /// <summary>The comment, or <see langword="null"/> when the participant wrote none.</summary>
    public string? Comment { get; }

    private SubjectReview(int stars, string? comment)
    {
        if (stars is < FewestStars or > MostStars)
        {
            throw new InvalidOperationException("The stars of a review must be from 1 to 5.");
        }

        if (comment?.Length > LongestComment)
        {
            throw new InvalidOperationException("The comment of a review must have at most 1,000 characters.");
        }

        Stars = stars;
        Comment = comment;
    }

    /// <summary>Accepts from 1 to 5 stars and a comment of 1,000 characters at most.</summary>
    /// <param name="stars">The stars given.</param>
    /// <param name="comment">The comment. Surrounding spaces are removed, and a blank one is no comment.</param>
    /// <returns>The review, or a refusal that names the rule it breaks.</returns>
    public static Result<SubjectReview> Create(int stars, string? comment)
    {
        if (stars is < FewestStars or > MostStars)
        {
            return Result<SubjectReview>.Failure(FeedbackAnswerErrorCodes.InvalidRating,
                "Give the trainer and the training from 1 to 5 stars each.");
        }

        var written = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();

        return written?.Length > LongestComment
            ? Result<SubjectReview>.Failure(FeedbackAnswerErrorCodes.CommentTooLong,
                $"A comment has at most {LongestComment} characters.")
            : Result<SubjectReview>.Success(new SubjectReview(stars, written));
    }

    /// <summary>Averages stars to one decimal, the only precision anybody reads them at.</summary>
    /// <param name="stars">The stars of the reviews, added up.</param>
    /// <param name="reviews">How many reviews there are, one at least.</param>
    /// <returns>The average, a half rounded up.</returns>
    internal static decimal AverageOf(int stars, int reviews)
        => Math.Round((decimal)stars / reviews, 1, MidpointRounding.AwayFromZero);

    // EF Core tracks a complex value by the instance its owner holds, so two aggregates never share one.
    internal static SubjectReview CopyOf(SubjectReview review) => new(review.Stars, review.Comment);

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Stars;
        yield return Comment;
    }
}
