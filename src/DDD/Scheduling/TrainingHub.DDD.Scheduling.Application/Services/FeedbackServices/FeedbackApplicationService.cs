using TrainingHub.Shared;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDD.Scheduling.Application.Services.FeedbackServices;

/// <inheritdoc />
public sealed class FeedbackApplicationService(
    IFeedbackSurveyRepository surveys,
    IFeedbackAnswerRepository answers,
    IRemovedAnswerRepository removedAnswers,
    IFeedbackRightRepository rights,
    IEnrollmentRepository enrollments,
    IAttendanceSheetRepository sheets,
    ITrainingSessionRepository sessions,
    ITrainingTitleQuery titles,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : IFeedbackApplicationService
{
    /// <inheritdoc />
    public Task<Result> GiveAsync(Guid enrollmentId, FeedbackRequest request, CancellationToken cancellationToken = default)
        => FeedbackChange.GiveAsync(enrollments, sheets, surveys, answers, removedAnswers, rights, unitOfWork, enrollmentId,
            UserId.Create(currentUserService.UserId), request, timeProvider.GetUtcNow(), cancellationToken);

    /// <inheritdoc />
    public async Task<Result<FeedbackAnswerDto>> GetOwnByEnrollmentIdAsync(
        Guid enrollmentId, CancellationToken cancellationToken = default)
    {
        var answer = await answers.GetOwnAsync(
            EnrollmentId.Create(enrollmentId), UserId.Create(currentUserService.UserId), cancellationToken);
        var survey = answer is null ? null : await surveys.GetBySessionAsync(answer.TrainingSessionId, cancellationToken);

        return answer is null || survey is null
            ? Result<FeedbackAnswerDto>.Failure(ErrorCodes.NotFound, "There is no answer for this enrollment.")
            : Result<FeedbackAnswerDto>.Success(FeedbackProjections.ToAnswerDto(answer, survey, timeProvider.GetUtcNow()));
    }

    /// <inheritdoc />
    public async Task<FeedbackRightDto> GetOwnRightAsync(CancellationToken cancellationToken = default)
        => FeedbackProjections.ToRightDto(
            await rights.GetByMemberAsync(UserId.Create(currentUserService.UserId), cancellationToken), timeProvider.GetUtcNow());

    /// <inheritdoc />
    public Task<Result> DeleteAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
        => FeedbackChange.DeleteAsync(
            answers, unitOfWork, enrollmentId, UserId.Create(currentUserService.UserId), cancellationToken);

    /// <inheritdoc />
    public async Task<Result<SessionFeedbackDto>> GetByTrainingSessionIdAsync(
        Guid trainingSessionId, CancellationToken cancellationToken = default)
    {
        var session = await OwnTrainingSessionChange.FindOwnAsync(
            sessions, TrainerId.Create(currentUserService.TrainerId), trainingSessionId, cancellationToken);
        var survey = session is null ? null : await surveys.GetBySessionAsync(session.Id, cancellationToken);

        return survey is null
            ? Result<SessionFeedbackDto>.Failure(ErrorCodes.NotFound, "This session has no survey.")
            : Result<SessionFeedbackDto>.Success(ToFeedbackDto(
                survey, await answers.GetBySessionsAsync([survey.TrainingSessionId], cancellationToken)));
    }

    /// <inheritdoc />
    public async Task<PagedResult<SurveyedSessionDto>> GetPageAsync(PageRequest paging, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paging);

        var page = await surveys.GetPageAsync(paging, cancellationToken);
        List<TrainingSessionId> sessionIds = [.. page.Items.Select(survey => survey.TrainingSessionId)];
        var surveyed = (await sessions.GetForEnrollmentsAsync(sessionIds, cancellationToken)).ToDictionary(session => session.Id);
        var given = (await answers.GetBySessionsAsync(sessionIds, cancellationToken)).ToLookup(answer => answer.TrainingSessionId);

        return await page.Map(survey =>
        {
            var session = surveyed[survey.TrainingSessionId];
            return new SurveyedSessionDto
            {
                TrainingSessionId = session.Id.Value,
                TrainingId = session.TrainingId.Value,
                StartsAt = session.Occurrences.Min(occurrence => occurrence.Schedule.StartsAt),
                EndsAt = session.Occurrences.Max(occurrence => occurrence.Schedule.EndsAt),
                Feedback = ToFeedbackDto(survey, [.. given[session.Id]])
            };
        }).WithTitlesAsync(titles, cancellationToken);
    }

    private static SessionFeedbackDto ToFeedbackDto(FeedbackSurvey survey, IReadOnlyCollection<FeedbackAnswer> given)
        => FeedbackProjections.ToFeedbackDto(
            survey.ClosesAt,
            given.Count,
            given.Sum(answer => answer.TrainerReview.Stars),
            given.Sum(answer => answer.TrainingReview.Stars));
}
