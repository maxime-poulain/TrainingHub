using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;

/// <summary>
/// What the participants of one completed session think of it, collected without keeping who said what
/// (ADR 0204).
/// </summary>
/// <remarks>
/// <para>
/// Two facts are kept apart. <see cref="Receipts"/> says which enrollments have answered, which is what
/// holds each of them to one answer. <see cref="Tally"/> adds up the ratings. An answer exists only
/// while it is being added: it is never stored, so nothing can tie it to its author, and nobody can
/// correct or withdraw it afterward.
/// </para>
/// <para>
/// Both live on the root, so its version settles two answers sent at once. Answering raises no
/// event: a fact that says who answered, or when, would be one more way to match an answer to a person.
/// </para>
/// </remarks>
public sealed class FeedbackSurvey : AggregateRoot<FeedbackSurveyId>
{
    /// <summary>
    /// How long answers are accepted after the session is completed.
    /// </summary>
    public static readonly TimeSpan AnswerPeriod = TimeSpan.FromDays(14);

    /// <summary>
    /// The completed session the survey is about.
    /// </summary>
    public TrainingSessionId TrainingSessionId { get; private set; }

    /// <summary>
    /// The instant answers stop being accepted, and from which the averages can be read. It belongs to the readers.
    /// </summary>
    public DateTimeOffset ClosesAt { get; private set; }

    /// <summary>
    /// The ratings received, added up.
    /// </summary>
    public FeedbackTally Tally { get; private set; } = FeedbackTally.Empty;

    /// <summary>
    /// The enrollments that have answered.
    /// </summary>
    public AnswerReceipts Receipts { get; private set; } = AnswerReceipts.None;

    private FeedbackSurvey(FeedbackSurveyId id, TrainingSessionId trainingSessionId, DateTimeOffset closesAt) : base(id)
    {
        TrainingSessionId = trainingSessionId;
        ClosesAt = closesAt;
    }

    /// <summary>
    /// Opens the survey of a session that has just been completed.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="completedAt">When it became completed, from which the fourteen days are counted.</param>
    /// <returns>The survey, without an answer, or a refusal when the session is not completed.</returns>
    public static Result<FeedbackSurvey> Open(TrainingSession session, DateTimeOffset completedAt)
    {
        ArgumentNullException.ThrowIfNull(session);

        return session.Status == TrainingSessionStatus.Completed
            ? Result<FeedbackSurvey>.Success(new FeedbackSurvey(FeedbackSurveyId.Generate(), session.Id, completedAt + AnswerPeriod))
            : Result<FeedbackSurvey>.Failure(FeedbackSurveyErrorCodes.SessionNotCompleted,
                "Participants are asked about a session once it is completed.");
    }

    /// <summary>
    /// Whether an enrollment is asked for its opinion: it is confirmed, and at least one class that was
    /// given counts it present or late.
    /// </summary>
    /// <remarks>
    /// Judged on the marks as they are now, so a mark corrected while the survey is open gives the right to
    /// answer or takes it away. An answer already given stays, because nothing can find it.
    /// </remarks>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="sheets">The attendance sheets of its session.</param>
    /// <returns><see langword="true"/> when the enrollment may answer.</returns>
    public static bool Invites(Enrollment enrollment, IEnumerable<AttendanceSheet> sheets)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(sheets);

        return enrollment.Status == EnrollmentStatus.Confirmed
            && sheets.Any(sheet => sheet.TrainingSessionId == enrollment.TrainingSessionId
                && sheet.Entries.Any(entry => entry.EnrollmentId == enrollment.Id
                    && OccurrenceEvaluation.Accepts(entry.Mark, sheet.Outcome)));
    }

    /// <summary>
    /// Adds the one answer of an enrollment to the tally.
    /// </summary>
    /// <param name="enrollment">The enrollment that answers.</param>
    /// <param name="sheets">The attendance sheets of the session.</param>
    /// <param name="answer">The four ratings.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal when the survey is closed, the enrollment has already answered or it attended no class.
    /// </returns>
    public Result Answer(
        Enrollment enrollment,
        IReadOnlyCollection<AttendanceSheet> sheets,
        FeedbackAnswer answer,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(answer);

        if (now >= ClosesAt)
        {
            return Result.Failure(FeedbackSurveyErrorCodes.Closed,
                "This survey is closed. Answers were accepted for 14 days after the session was completed.");
        }

        return Receipts.With(enrollment.Id).Match(
            receipts =>
            {
                if (enrollment.TrainingSessionId != TrainingSessionId || !Invites(enrollment, sheets))
                {
                    return Result.Failure(FeedbackSurveyErrorCodes.NotInvited,
                        "Only a participant present at one class or more can answer.");
                }

                Receipts = receipts;
                Tally = Tally.With(answer);
                return Result.Success();
            },
            Result.Failure);
    }
}
