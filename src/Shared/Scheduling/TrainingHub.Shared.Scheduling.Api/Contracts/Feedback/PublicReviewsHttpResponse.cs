using TrainingHub.Shared.Api.Contracts.Pagination;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;

/// <summary>What anybody reads of the opinions about a trainer or a training, on its public page.</summary>
public sealed class PublicReviewsHttpResponse
{
    /// <summary>The rating, or <see langword="null"/> while nobody has given one.</summary>
    public PublicRatingHttpResponse? Rating { get; init; }

    /// <summary>One page of the comments, the latest first. A rating given without a comment is not counted here.</summary>
    public required PagedHttpResponse<PublicCommentHttpResponse> Comments { get; init; }
}
