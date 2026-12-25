using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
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
/// </remarks>
public sealed class FeedbackAnswer : AggregateRoot<FeedbackAnswerId>
{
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
    /// <param name="now">The present instant.</param>
    /// <returns>The answer, or a refusal when the survey is closed or the enrollment is not invited.</returns>
    public static Result<FeedbackAnswer> Give(
        FeedbackSurvey survey,
        Enrollment enrollment,
        IReadOnlyCollection<AttendanceSheet> sheets,
        SubjectReview trainerReview,
        SubjectReview trainingReview,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(survey);
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(trainerReview);
        ArgumentNullException.ThrowIfNull(trainingReview);

        return survey.Admits(enrollment, sheets, now).Match(
            () => Result<FeedbackAnswer>.Success(
                new FeedbackAnswer(FeedbackAnswerId.Generate(), survey.TrainingSessionId, enrollment.Id, enrollment.Participant)
                {
                    TrainerReview = trainerReview,
                    TrainingReview = trainingReview
                }),
            Result<FeedbackAnswer>.Failure);
    }

    /// <summary>
    /// Replaces both reviews while the survey accepts answers.
    /// </summary>
    /// <remarks>
    /// Whether the author is still invited is not asked again: a mark corrected to absent takes away the
    /// right to give an answer, never one already given (ENR-95).
    /// </remarks>
    /// <param name="survey">The survey of the session.</param>
    /// <param name="trainerReview">What the participant now says of the trainer.</param>
    /// <param name="trainingReview">What the participant now says of the training.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal once the survey is closed.</returns>
    public Result Change(FeedbackSurvey survey, SubjectReview trainerReview, SubjectReview trainingReview, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(survey);
        ArgumentNullException.ThrowIfNull(trainerReview);
        ArgumentNullException.ThrowIfNull(trainingReview);

        return survey.AcceptsAnswersAt(now).Bind(() =>
        {
            TrainerReview = trainerReview;
            TrainingReview = trainingReview;
            return Result.Success();
        });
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
}
