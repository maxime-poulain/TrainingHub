using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;

/// <summary>
/// An answer the administration removed for one of its comments, kept for the administration alone. It is also a
/// warning to its author (ADR 0222).
/// </summary>
/// <remarks>
/// <para>
/// It takes the place of the <see cref="FeedbackAnswer"/>, which is deleted in the same save. No average and no page of
/// comments has to know that removals exist, and the author has nothing left to change or to delete.
/// </para>
/// <para>
/// The account is not suspended. The warnings go with it.
/// </para>
/// </remarks>
public sealed class RemovedAnswer : AggregateRoot<RemovedAnswerId>
{
    /// <summary>How many warnings take the right to comment away.</summary>
    public const int MostWarnings = 3;

    /// <summary>The session the answer was about, or <see langword="null"/> once retention forgot it.</summary>
    public TrainingSessionId? TrainingSessionId { get; private set; }

    /// <summary>The enrollment that answered, or <see langword="null"/> once retention forgot it.</summary>
    public EnrollmentId? EnrollmentId { get; private set; }

    /// <summary>
    /// The account that answered, or <see langword="null"/> when retention had already forgotten it. Only the recorded
    /// search of an administrator and the notice to this very account read it.
    /// </summary>
    public UserId? Author { get; private set; }

    /// <summary>Which warning of its author this is, from 1, or <see langword="null"/> without an author to warn.</summary>
    public int? WarningNumber { get; private set; }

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

    /// <summary>Whether a member may still write comments.</summary>
    /// <param name="removedAnswers">The answers of that member the administration removed.</param>
    /// <returns><see langword="false"/> from their third warning on.</returns>
    public static bool AllowsComments(IReadOnlyCollection<RemovedAnswer> removedAnswers)
    {
        ArgumentNullException.ThrowIfNull(removedAnswers);

        return removedAnswers.Count < MostWarnings;
    }

    /// <summary>
    /// Removes a whole answer because of one reported comment: both comments and all its stars.
    /// </summary>
    /// <param name="answer">The answer, which the caller deletes in the same save.</param>
    /// <param name="reportId">The report of the comment.</param>
    /// <param name="earlier">The answers of the same author the administration already removed.</param>
    /// <param name="removedBy">The administrator who decides.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// What the administration keeps of the answer, or a refusal when the report is gone or was decided before.
    /// </returns>
    public static Result<RemovedAnswer> Replace(
        FeedbackAnswer answer,
        CommentReportId reportId,
        IReadOnlyCollection<RemovedAnswer> earlier,
        UserId removedBy,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(reportId);
        ArgumentNullException.ThrowIfNull(earlier);
        ArgumentNullException.ThrowIfNull(removedBy);

        return answer.Undecided(reportId).Match(
            report => Result<RemovedAnswer>.Success(TakingThePlaceOf(answer, report, earlier.Count, removedBy, now)),
            Result<RemovedAnswer>.Failure);
    }

    /// <summary>
    /// Forgets the session and the enrollment, in the save that unlinks the enrollment from its participant (RET-04,
    /// ADR 0184).
    /// </summary>
    /// <remarks>
    /// The author stays, or the warnings would run out with time. What stays no longer says which session they followed,
    /// and leads to no enrollment.
    /// </remarks>
    /// <returns>Success.</returns>
    public Result UnlinkEnrollment()
    {
        EnrollmentId = null;
        TrainingSessionId = null;
        return Result.Success();
    }

    private static RemovedAnswer TakingThePlaceOf(
        FeedbackAnswer answer, CommentReport report, int earlierWarnings, UserId removedBy, DateTimeOffset now)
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
        removed.WarningNumber = earlierWarnings + 1;
        removed.AddDomainEvent(new AnswerRemovedDomainEvent(removed.Id));
        return removed;
    }
}
