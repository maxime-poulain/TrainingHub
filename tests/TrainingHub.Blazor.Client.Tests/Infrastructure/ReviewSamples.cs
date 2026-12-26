using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Tests.Infrastructure;

/// <summary>What the API answers about the public reviews, built once for the component and both pages.</summary>
internal static class ReviewSamples
{
    /// <summary>A subject nobody has rated.</summary>
    public static PublicReviewsHttpResponse Nothing() => new() { Comments = Page(1, 0) };

    /// <summary>A rated subject, with one page of the comments on it, five a page.</summary>
    /// <param name="total">How many comments there are, numbered from 1, the latest having the highest number.</param>
    /// <param name="page">The page asked for.</param>
    /// <param name="average">The average.</param>
    /// <param name="range">The range of the number of ratings.</param>
    public static PublicReviewsHttpResponse Rated(int total, int page = 1, double average = 4.3, string range = "FiveOrMore") => new()
    {
        Rating = new PublicRatingHttpResponse { Average = average, Range = range },
        Comments = Page(page, total)
    };

    private static PagedHttpResponseOfPublicCommentHttpResponse Page(int page, int total) => new()
    {
        Items = [.. Enumerable.Range(1, total).Reverse().Skip((page - 1) * 5).Take(5)
            .Select(rank => new PublicCommentHttpResponse { CommentId = Guid.NewGuid(), Text = $"Comment {rank}" })],
        Page = page,
        PageSize = 5,
        TotalCount = total,
        TotalPages = Math.Max(1, (total + 4) / 5)
    };
}
