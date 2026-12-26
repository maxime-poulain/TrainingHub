using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;

/// <summary>
/// What one participant thinks of a completed session: a review of the trainer and one of the training,
/// kept with its author, whom nobody else may learn (ADR 0220).
/// </summary>
/// <remarks>
/// <para>
/// An aggregate of its own rather than an entity of the <see cref="FeedbackSurvey"/>: no rule spans two
/// answers, so two participants who answer at the same instant never collide. The unique index over the
/// enrollment holds each of them to one answer.
/// </para>
/// <para>
/// It raises no event. An outbox row that says somebody answered, and when, would help match a comment to
/// its author.
/// </para>
/// <para>
/// It holds the reports of its two comments, one each at most, so the version of the answer settles two
/// administrators who decide at once, and an author who writes or deletes meanwhile (ADR 0222).
/// </para>
/// </remarks>
public sealed class FeedbackAnswer : AggregateRoot<FeedbackAnswerId>
{
    private readonly List<CommentReport> _reports = [];

    /// <summary>
    /// The completed session the answer is about, which names the trainer and the training reviewed.
    /// </summary>
    public TrainingSessionId TrainingSessionId { get; private set; }

    /// <summary>
    /// The enrollment that gave the right to answer.
    /// </summary>
    public EnrollmentId EnrollmentId { get; private set; }

    /// <summary>
    /// The account that answered. No read model, contract, event or message may carry it (ADR 0220).
    /// </summary>
    public UserId Author { get; private set; }

    /// <summary>
    /// What the participant says of the trainer responsible for the session.
    /// </summary>
    public SubjectReview TrainerReview { get; private set; } = null!;

    /// <summary>
    /// What the participant says of the training, judged against its description, prerequisites and topics.
    /// </summary>
    public SubjectReview TrainingReview { get; private set; } = null!;

    /// <summary>
    /// Names the comment on the trainer to its readers, whether or not one is written.
    /// </summary>
    public FeedbackCommentId TrainerCommentId { get; private set; } = null!;

    /// <summary>
    /// Names the comment on the training to its readers, whether or not one is written.
    /// </summary>
    public FeedbackCommentId TrainingCommentId { get; private set; } = null!;

    /// <summary>
    /// The reports of the two comments, one each at most.
    /// </summary>
    public IReadOnlyCollection<CommentReport> Reports => _reports.AsReadOnly();

    /// <summary>
    /// Whether retention already forgot who answered, so that nobody can be found or warned.
    /// </summary>
    public bool AuthorIsForgotten => Author.Value == Id.Value;

    private FeedbackAnswer(FeedbackAnswerId id, TrainingSessionId trainingSessionId, EnrollmentId enrollmentId, UserId author)
        : base(id)
    {
        TrainingSessionId = trainingSessionId;
        EnrollmentId = enrollmentId;
        Author = author;
    }

    /// <summary>
    /// Records the first answer of an enrollment, provided its survey admits it.
    /// </summary>
    /// <param name="survey">The survey of the session.</param>
    /// <param name="enrollment">The enrollment that answers.</param>
    /// <param name="sheets">The attendance sheets of the session.</param>
    /// <param name="trainerReview">What the participant says of the trainer.</param>
    /// <param name="trainingReview">What the participant says of the training.</param>
    /// <param name="removedAnswers">The answers of this participant the administration removed.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// The answer, or a refusal when the administration removed the answer of this enrollment, the survey is closed,
    /// the enrollment is not invited, or its participant may give stars alone and wrote a comment.
    /// </returns>
    public static Result<FeedbackAnswer> Give(
        FeedbackSurvey survey,
        Enrollment enrollment,
        IReadOnlyCollection<AttendanceSheet> sheets,
        SubjectReview trainerReview,
        SubjectReview trainingReview,
        IReadOnlyCollection<RemovedAnswer> removedAnswers,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(survey);
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(trainerReview);
        ArgumentNullException.ThrowIfNull(trainingReview);
        ArgumentNullException.ThrowIfNull(removedAnswers);

        if (removedAnswers.Any(removed => removed.EnrollmentId == enrollment.Id))
        {
            return Result<FeedbackAnswer>.Failure(FeedbackAnswerErrorCodes.Removed,
                "An administrator removed your answer, so you can no longer answer for this session.");
        }

        var result = survey.Admits(enrollment, sheets, now)
            .Bind(() => !RemovedAnswer.AllowsComments(removedAnswers) && (trainerReview.Comment ?? trainingReview.Comment) is not null
                ? CommentNotAllowed()
                : Result.Success());

        return result.Match(
            () => Result<FeedbackAnswer>.Success(
                new FeedbackAnswer(FeedbackAnswerId.Generate(), survey.TrainingSessionId, enrollment.Id, enrollment.Participant)
                {
                    TrainerReview = trainerReview,
                    TrainingReview = trainingReview,
                    TrainerCommentId = FeedbackCommentId.Generate(),
                    TrainingCommentId = FeedbackCommentId.Generate()
                }),
            Result<FeedbackAnswer>.Failure);
    }

    /// <summary>
    /// Replaces both reviews while the survey accepts answers.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Whether the author is still invited is not asked again: a mark corrected to absent takes away the
    /// right to give an answer, never one already given (ENR-95).
    /// </para>
    /// <para>
    /// A report ends when its comment is taken away. While it waits, a new text leaves it in place, and the
    /// administration judges the text as it then stands. A comment the administration kept can be reported again
    /// once its text has changed.
    /// </para>
    /// </remarks>
    /// <param name="survey">The survey of the session.</param>
    /// <param name="trainerReview">What the participant now says of the trainer.</param>
    /// <param name="trainingReview">What the participant now says of the training.</param>
    /// <param name="removedAnswers">The answers of this author the administration removed.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal once the survey is closed, or for a new text by an author who may no longer comment.
    /// They may still leave a comment as it is, or take it away.
    /// </returns>
    public Result Change(
        FeedbackSurvey survey,
        SubjectReview trainerReview,
        SubjectReview trainingReview,
        IReadOnlyCollection<RemovedAnswer> removedAnswers,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(survey);
        ArgumentNullException.ThrowIfNull(trainerReview);
        ArgumentNullException.ThrowIfNull(trainingReview);
        ArgumentNullException.ThrowIfNull(removedAnswers);

        return survey.AcceptsAnswersAt(now).Bind(() =>
        {
            if (!RemovedAnswer.AllowsComments(removedAnswers)
                && (WritesAnew(TrainerReview, trainerReview) || WritesAnew(TrainingReview, trainingReview)))
            {
                return CommentNotAllowed();
            }

            EndReportsOf(ReviewSubject.Trainer, TrainerReview, trainerReview);
            EndReportsOf(ReviewSubject.Training, TrainingReview, trainingReview);
            TrainerReview = trainerReview;
            TrainingReview = trainingReview;
            return Result.Success();
        });
    }

    /// <summary>
    /// Asks the administration to look at one of the two comments. Visitors read it until it decides.
    /// </summary>
    /// <param name="commentId">The comment, as its readers know it.</param>
    /// <param name="ground">Why it is reported.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, also when the comment already waits for a decision, in which case nothing changes. A refusal when
    /// there is no such comment to read, or when the administration already kept this very text.
    /// </returns>
    public Result ReportComment(FeedbackCommentId commentId, ReportGround ground, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(commentId);
        ArgumentNullException.ThrowIfNull(ground);

        if (SubjectOf(commentId) is not { } subject || ReviewOf(subject).Comment is null)
        {
            return Result.Failure(ErrorCodes.NotFound, "This comment no longer exists.");
        }

        var report = _reports.Find(candidate => candidate.Subject == subject);
        if (report?.Status == ReportStatus.Kept)
        {
            return Result.Failure(FeedbackAnswerErrorCodes.CommentKept,
                "An administrator already read this comment and decided to keep it.");
        }

        if (report is null)
        {
            _reports.Add(CommentReport.Open(subject, ground, now));
        }

        return Result.Success();
    }

    /// <summary>
    /// Keeps a reported comment. Nobody can report it again until its author rewrites it.
    /// </summary>
    /// <param name="reportId">The report.</param>
    /// <param name="decidedBy">The administrator who decides.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal when the report is gone or was decided before.</returns>
    public Result KeepComment(CommentReportId reportId, UserId decidedBy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reportId);
        ArgumentNullException.ThrowIfNull(decidedBy);

        return Undecided(reportId).Match(
            report =>
            {
                report.Keep(decidedBy, now);
                return Result.Success();
            },
            Result.Failure);
    }

    /// <summary>
    /// Forgets who answered, in the save that unlinks the enrollment from its participant (RET-04, ADR 0184).
    /// </summary>
    /// <remarks>
    /// The answer names its enrollment, so an author kept here would lead from an unlinked enrollment back to
    /// the account. As there, the key becomes the row's own. The reviews stay, and nothing refuses this today.
    /// </remarks>
    /// <returns>Success.</returns>
    public Result UnlinkAuthor()
    {
        Author = UserId.Create(Id.Value);
        return Result.Success();
    }

    // What the comment is about, or nothing when neither of the two has this identifier.
    private ReviewSubject? SubjectOf(FeedbackCommentId commentId)
    {
        if (commentId == TrainerCommentId)
        {
            return ReviewSubject.Trainer;
        }

        return commentId == TrainingCommentId ? ReviewSubject.Training : null;
    }

    private SubjectReview ReviewOf(ReviewSubject subject) => subject == ReviewSubject.Trainer ? TrainerReview : TrainingReview;

    /// <summary>The report an administrator is about to decide on.</summary>
    /// <param name="reportId">The report.</param>
    /// <returns>The report, or a refusal when it is gone or was decided before.</returns>
    internal Result<CommentReport> Undecided(CommentReportId reportId)
        => _reports.Find(candidate => candidate.Id == reportId) switch
        {
            null => Result<CommentReport>.Failure(ErrorCodes.NotFound, "This report no longer exists."),
            { Status: var status } when status != ReportStatus.Pending => Result<CommentReport>.Failure(
                FeedbackAnswerErrorCodes.ReportAlreadyDecided, "An administrator already decided about this comment."),
            var report => Result<CommentReport>.Success(report)
        };

    private void EndReportsOf(ReviewSubject subject, SubjectReview before, SubjectReview after)
        => _reports.RemoveAll(report => report.Subject == subject
            && (after.Comment is null || (report.Status == ReportStatus.Kept && after.Comment != before.Comment)));

    private static bool WritesAnew(SubjectReview before, SubjectReview after)
        => after.Comment is not null && after.Comment != before.Comment;

    private static Result CommentNotAllowed()
        => Result.Failure(FeedbackAnswerErrorCodes.CommentNotAllowed,
            "You can no longer write comments, because administrators removed your comments three times. You can still give stars.");
}
