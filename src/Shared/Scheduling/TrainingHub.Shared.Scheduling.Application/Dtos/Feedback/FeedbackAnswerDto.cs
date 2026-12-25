namespace TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

/// <summary>
/// A participant's answer, as they alone read it back.
/// </summary>
/// <param name="Trainer">What they said of the trainer.</param>
/// <param name="Training">What they said of the training.</param>
/// <param name="ClosesAt">The first instant at which a change is refused.</param>
/// <param name="CanChange">Whether the answer may still be changed. It may be deleted at any time.</param>
public sealed record FeedbackAnswerDto(
    SubjectReviewDto Trainer, SubjectReviewDto Training, DateTimeOffset ClosesAt, bool CanChange);

/// <summary>
/// What was said of one subject.
/// </summary>
/// <param name="Stars">The stars, from 1 to 5.</param>
/// <param name="Comment">The comment, or <see langword="null"/> when none was written.</param>
public sealed record SubjectReviewDto(int Stars, string? Comment);
