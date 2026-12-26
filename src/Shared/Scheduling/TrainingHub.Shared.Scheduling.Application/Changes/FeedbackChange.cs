using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>What a participant sends: a review of the trainer and one of the training.</summary>
/// <param name="Trainer">What they say of the trainer.</param>
/// <param name="Training">What they say of the training.</param>
public sealed record FeedbackRequest(SubjectReviewRequest Trainer, SubjectReviewRequest Training);

/// <summary>What a participant says of one subject.</summary>
/// <param name="Stars">The stars, from 1 to 5.</param>
/// <param name="Comment">The comment, if they wrote one.</param>
public sealed record SubjectReviewRequest(int Stars, string? Comment);

/// <summary>
/// A participant giving, changing or deleting their answer to the survey of a session they followed, once for
/// both stacks.
/// </summary>
/// <remarks>
/// Nothing on this path tells anybody who answered: no event is raised, nothing is published and nothing is
/// logged (ADR 0220).
/// </remarks>
public static class FeedbackChange
{
    private const string AnswerChanged =
        "Your answer changed at the same time, so this request was not recorded. Read your answer again, then try again.";

    /// <summary>
    /// Records the caller's answer to the survey of their session, or replaces the one they gave.
    /// </summary>
    /// <param name="enrollments">Where the caller's enrollment is found.</param>
    /// <param name="sheets">Where the attendance of the session is read.</param>
    /// <param name="surveys">Where the survey is found.</param>
    /// <param name="answers">Where the answer is found and staged.</param>
    /// <param name="removedAnswers">Where the answers of the caller that the administration removed are found.</param>
    /// <param name="rights">Where the warnings and the suspension of the caller are found.</param>
    /// <param name="unitOfWork">Scheduling's unit of work.</param>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="participant">The caller's account.</param>
    /// <param name="request">The two reviews.</param>
    /// <param name="now">The present instant, read once by the use case.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the answer was refused.</returns>
    public static async Task<Result> GiveAsync(
        IEnrollmentRepository enrollments,
        IAttendanceSheetRepository sheets,
        IFeedbackSurveyRepository surveys,
        IFeedbackAnswerRepository answers,
        IRemovedAnswerRepository removedAnswers,
        IFeedbackRightRepository rights,
        ISchedulingUnitOfWork unitOfWork,
        Guid enrollmentId,
        UserId participant,
        FeedbackRequest request,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(surveys);
        ArgumentNullException.ThrowIfNull(answers);
        ArgumentNullException.ThrowIfNull(removedAnswers);
        ArgumentNullException.ThrowIfNull(rights);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(request);

        var enrollment = await EnrollmentChange.FindOwnAsync(enrollments, participant, enrollmentId, cancellationToken);
        var survey = enrollment is null ? null : await surveys.GetBySessionAsync(enrollment.TrainingSessionId, cancellationToken);
        if (enrollment is null || survey is null)
        {
            return Result.Failure(ErrorCodes.NotFound, "There is no survey for this enrollment.");
        }

        var given = await answers.GetOwnAsync(enrollment.Id, participant, cancellationToken);
        var attendance = given is null
            ? await sheets.GetBySessionAsync(enrollment.TrainingSessionId, cancellationToken)
            : [];

        // Read after the answer: one removed meanwhile is missing above, and is then always found here.
        var removed = await removedAnswers.GetByMemberAsync(participant, cancellationToken);
        var right = await rights.GetByMemberAsync(participant, cancellationToken);

        var result = SubjectReview.Create(request.Trainer.Stars, request.Trainer.Comment).Match(
            trainerReview => SubjectReview.Create(request.Training.Stars, request.Training.Comment).Match(
                trainingReview => given is null
                    ? FeedbackAnswer.Give(survey, enrollment, attendance, trainerReview, trainingReview, removed, right, now)
                        .Tap(answers.Add)
                        .Match(_ => Result.Success(), Result.Failure)
                    : given.Change(survey, trainerReview, trainingReview, right, now).Tap(() => answers.Update(given)),
                Result.Failure),
            Result.Failure);

        return await result.MatchAsync(() => SaveAsync(unitOfWork, cancellationToken), Result.FailureAsync);
    }

    /// <summary>
    /// Deletes the caller's answer, its stars and comments included, whether or not the survey is still open.
    /// </summary>
    /// <param name="answers">Where the answer is found and staged.</param>
    /// <param name="unitOfWork">Scheduling's unit of work.</param>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="participant">The caller's account.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why nothing was deleted.</returns>
    public static async Task<Result> DeleteAsync(
        IFeedbackAnswerRepository answers,
        ISchedulingUnitOfWork unitOfWork,
        Guid enrollmentId,
        UserId participant,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answers);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        var answer = await answers.GetOwnAsync(EnrollmentId.Create(enrollmentId), participant, cancellationToken);
        if (answer is null)
        {
            return Result.Failure(ErrorCodes.NotFound, "There is no answer for this enrollment.");
        }

        answers.Delete(answer);
        return await SaveAsync(unitOfWork, cancellationToken);
    }

    private static async ValueTask<Result> SaveAsync(ISchedulingUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (Exception exception) when (exception is ConcurrencyConflictException or UniqueConstraintViolationException)
        {
            // The same participant, from another tab: a second first answer meets the unique index, and a
            // change or a deletion meets the version. Nothing of this request was kept.
            return Result.Failure(ErrorCodes.ConcurrencyConflict, AnswerChanged);
        }
    }
}
