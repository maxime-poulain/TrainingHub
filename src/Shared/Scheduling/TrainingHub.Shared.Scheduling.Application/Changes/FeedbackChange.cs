using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>The four ratings a participant sends.</summary>
/// <param name="Content">The rating of what was taught.</param>
/// <param name="Trainer">The rating of the trainer.</param>
/// <param name="Organization">The rating of the organization.</param>
/// <param name="Recommendation">How willingly they would recommend it.</param>
public sealed record FeedbackRequest(int Content, int Trainer, int Organization, int Recommendation);

/// <summary>
/// A participant answering the survey of a session they followed, once for both stacks.
/// </summary>
/// <remarks>
/// Nothing on this path names the ratings and the participant together outside this call: no event is
/// raised, nothing is published and nothing is logged (ADR 0204).
/// </remarks>
public static class FeedbackChange
{
    private const string SurveyChanged =
        "Another answer to this survey arrived at the same time, so yours was not recorded. Send it again.";

    /// <summary>
    /// Adds the caller's answer to the survey of their session.
    /// </summary>
    /// <param name="enrollments">Where the caller's enrollment is found.</param>
    /// <param name="sheets">Where the attendance of the session is read.</param>
    /// <param name="surveys">Where the survey is found and staged.</param>
    /// <param name="unitOfWork">Scheduling's unit of work.</param>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="participant">The caller's account.</param>
    /// <param name="request">The four ratings.</param>
    /// <param name="now">The present instant, read once by the use case.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the answer was refused.</returns>
    public static async Task<Result> AnswerAsync(
        IEnrollmentRepository enrollments,
        IAttendanceSheetRepository sheets,
        IFeedbackSurveyRepository surveys,
        ISchedulingUnitOfWork unitOfWork,
        Guid enrollmentId,
        UserId participant,
        FeedbackRequest request,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(surveys);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(request);

        var enrollment = await EnrollmentChange.FindOwnAsync(enrollments, participant, enrollmentId, cancellationToken);
        var survey = enrollment is null ? null : await surveys.GetBySessionAsync(enrollment.TrainingSessionId, cancellationToken);
        if (enrollment is null || survey is null)
        {
            return Result.Failure(ErrorCodes.NotFound, "There is no survey for this enrollment.");
        }

        var attendance = await sheets.GetBySessionAsync(enrollment.TrainingSessionId, cancellationToken);
        var result = FeedbackAnswer
            .Create(request.Content, request.Trainer, request.Organization, request.Recommendation)
            .Match(answer => survey.Answer(enrollment, attendance, answer, now), Result.Failure);

        return await result.MatchAsync(
            async () =>
            {
                surveys.Update(survey);

                try
                {
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }
                catch (ConcurrencyConflictException)
                {
                    // Another answer reached the survey between the read and this save: the same
                    // participant's from another tab, or somebody else's. Nothing of this one was kept.
                    return Result.Failure(ErrorCodes.ConcurrencyConflict, SurveyChanged);
                }

                return Result.Success();
            },
            Result.FailureAsync);
    }
}
