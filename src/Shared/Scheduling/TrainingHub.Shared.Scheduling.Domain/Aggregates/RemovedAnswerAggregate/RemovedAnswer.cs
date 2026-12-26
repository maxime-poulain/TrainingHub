using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;

/// <summary>
/// An answer the administration removed for one of its comments, kept for the administration alone (ADR 0222).
/// </summary>
/// <remarks>
/// <para>
/// It takes the place of the <see cref="FeedbackAnswer"/>, which is deleted in the same save. No average and no page of
/// comments has to know that removals exist, and the author has nothing left to change or to delete.
/// </para>
/// <para>
/// What the removal costs its author is counted on their <see cref="FeedbackRightAggregate.FeedbackRight"/> (ADR 0225).
/// </para>
/// </remarks>
public sealed class RemovedAnswer : AggregateRoot<RemovedAnswerId>
{
    /// <summary>
    /// The session the answer was about, or <see langword="null"/> when cleanup forgot it before ADR 0225.
    /// </summary>
    public TrainingSessionId? TrainingSessionId { get; private set; }

    /// <summary>
    /// The enrollment that answered, or <see langword="null"/> when nobody knew its participant any more at the removal.
    /// </summary>
    public EnrollmentId? EnrollmentId { get; private set; }

    /// <summary>
    /// The account that answered, or <see langword="null"/> once retention forgot it. Only the recorded search of an
    /// administrator, the warnings of this very account and the notice to it read it.
    /// </summary>
    public UserId? Author { get; private set; }

    /// <summary>
    /// Whether retention already forgot who answered, so that nobody can be found or warned.
    /// </summary>
    public bool AuthorIsForgotten => Author is null;

    /// <summary>What the answer said of the trainer.</summary>
    public SubjectReview TrainerReview { get; private set; } = null!;

    /// <summary>What the answer said of the training.</summary>
    public SubjectReview TrainingReview { get; private set; } = null!;

    /// <summary>Which of the two comments was reported and led to the removal.</summary>
    public ReviewSubject Subject { get; private set; }

    /// <summary>Why it was reported.</summary>
    public ReportGround Ground { get; private set; }

    /// <summary>When it was reported.</summary>
    public DateTimeOffset ReportedAt { get; private set; }

    /// <summary>The administrator who removed the answer.</summary>
    public UserId RemovedBy { get; private set; }

    /// <summary>When they did.</summary>
    public DateTimeOffset RemovedAt { get; private set; }

    private RemovedAnswer(
        RemovedAnswerId id,
        ReviewSubject subject,
        ReportGround ground,
        DateTimeOffset reportedAt,
        UserId removedBy,
        DateTimeOffset removedAt) : base(id)
    {
        Subject = subject;
        Ground = ground;
        ReportedAt = reportedAt;
        RemovedBy = removedBy;
        RemovedAt = removedAt;
    }

    /// <summary>
    /// Removes a whole answer because of one reported comment: both comments and all its stars.
    /// </summary>
    /// <param name="answer">The answer, which the caller deletes in the same save.</param>
    /// <param name="reportId">The report of the comment.</param>
    /// <param name="removedBy">The administrator who decides.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// What the administration keeps of the answer, or a refusal when the report is gone or was decided before.
    /// </returns>
    public static Result<RemovedAnswer> Replace(
        FeedbackAnswer answer,
        CommentReportId reportId,
        UserId removedBy,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(reportId);
        ArgumentNullException.ThrowIfNull(removedBy);

        return answer.Undecided(reportId).Match(
            report => Result<RemovedAnswer>.Success(TakingThePlaceOf(answer, report, removedBy, now)),
            Result<RemovedAnswer>.Failure);
    }

    /// <summary>
    /// Forgets who answered, in the save that unlinks the enrollment from its participant (RET-04, ADR 0184), as any other
    /// answer does.
    /// </summary>
    /// <remarks>
    /// The enrollment and the session stay, and lead to no account any more. While the warning this removal gave may still
    /// count, the answer is deleted instead, because the instant of the removal would lead to the warned member
    /// (<see cref="FeedbackRightAggregate.FeedbackRight.MayCount"/>, ADR 0225).
    /// </remarks>
    /// <returns>Success.</returns>
    public Result UnlinkAuthor()
    {
        Author = null;
        return Result.Success();
    }

    private static RemovedAnswer TakingThePlaceOf(
        FeedbackAnswer answer, CommentReport report, UserId removedBy, DateTimeOffset now)
    {
        var removed = new RemovedAnswer(
            RemovedAnswerId.Create(report.Id.Value), report.Subject, report.Ground, report.ReportedAt, removedBy, now)
        {
            TrainingSessionId = answer.TrainingSessionId,
            TrainerReview = SubjectReview.CopyOf(answer.TrainerReview),
            TrainingReview = SubjectReview.CopyOf(answer.TrainingReview)
        };
        if (answer.AuthorIsForgotten)
        {
            return removed;
        }

        removed.EnrollmentId = answer.EnrollmentId;
        removed.Author = answer.Author;
        removed.AddDomainEvent(new AnswerRemovedDomainEvent(removed.Id));
        return removed;
    }
}
