using TrainingHub.Shared.Common.Pagination;

namespace TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

/// <summary>
/// What anybody reads of the opinions about a trainer or a training (ADR 0223).
/// </summary>
/// <param name="Rating">The rating, or <see langword="null"/> while nobody has given one.</param>
/// <param name="Comments">One page of the comments, the latest first.</param>
public sealed record PublicReviewsDto(PublicRatingDto? Rating, PagedResult<PublicCommentDto> Comments);

/// <summary>
/// The average of the ratings, with the range their number falls in.
/// </summary>
/// <param name="Average">The average, out of 5, to one decimal.</param>
/// <param name="Range">The name of the range. The exact number is not told.</param>
public sealed record PublicRatingDto(decimal Average, string Range);

/// <summary>
/// One comment, and nothing about where it comes from: no name, date, session or stars.
/// </summary>
/// <param name="CommentId">Names this comment alone, so that it can be reported (ADR 0224).</param>
/// <param name="Text">What the participant wrote.</param>
public sealed record PublicCommentDto(Guid CommentId, string Text);
