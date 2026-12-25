using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;

/// <summary>
/// The fourteen days during which the participants of one completed session may say what they think of it
/// (ADR 0220).
/// </summary>
/// <remarks>
/// It says whom it asks and until when. Each answer is a <see cref="FeedbackAnswerAggregate.FeedbackAnswer"/>
/// of its own, which the survey admits or refuses. Nothing about the survey changes once it is open.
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
    /// The instant answers stop being accepted or changed.
    /// </summary>
    public DateTimeOffset ClosesAt { get; private set; }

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
    /// <returns>The survey, or a refusal when the session is not completed.</returns>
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
    /// answer or takes it away. An answer already given stays.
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
    /// Whether an enrollment may give its answer now.
    /// </summary>
    /// <param name="enrollment">The enrollment that answers.</param>
    /// <param name="sheets">The attendance sheets of the session.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal when the survey is closed or the enrollment attended no class.</returns>
    public Result Admits(Enrollment enrollment, IReadOnlyCollection<AttendanceSheet> sheets, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(sheets);

        return AcceptsAnswersAt(now).Bind(() =>
            enrollment.TrainingSessionId == TrainingSessionId && Invites(enrollment, sheets)
                ? Result.Success()
                : Result.Failure(FeedbackSurveyErrorCodes.NotInvited,
                    "Only a participant present at one class or more can answer."));
    }

    /// <summary>
    /// Whether answers may still be given or changed.
    /// </summary>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal from the closing instant on.</returns>
    public Result AcceptsAnswersAt(DateTimeOffset now) => now < ClosesAt
        ? Result.Success()
        : Result.Failure(FeedbackSurveyErrorCodes.Closed,
            "This survey is closed. Answers were accepted for 14 days after the session was completed.");
}
