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
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDD.Scheduling.Application.Services.FeedbackServices;

/// <inheritdoc />
public sealed class FeedbackApplicationService(
    IFeedbackSurveyRepository surveys,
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
    public Task<Result> AnswerAsync(Guid enrollmentId, FeedbackRequest request, CancellationToken cancellationToken = default)
        => FeedbackChange.AnswerAsync(enrollments, sheets, surveys, unitOfWork, enrollmentId,
            UserId.Create(currentUserService.UserId), request, timeProvider.GetUtcNow(), cancellationToken);

    /// <inheritdoc />
    public async Task<Result<SessionFeedbackDto>> GetByTrainingSessionIdAsync(
        Guid trainingSessionId, CancellationToken cancellationToken = default)
    {
        var session = await OwnTrainingSessionChange.FindOwnAsync(
            sessions, TrainerId.Create(currentUserService.TrainerId), trainingSessionId, cancellationToken);
        var survey = session is null ? null : await surveys.GetBySessionAsync(session.Id, cancellationToken);

        return survey is null
            ? Result<SessionFeedbackDto>.Failure(ErrorCodes.NotFound, "This session has no survey.")
            : Result<SessionFeedbackDto>.Success(
                FeedbackProjections.ToFeedbackDto(survey.ClosesAt, survey.Tally, timeProvider.GetUtcNow()));
    }

    /// <inheritdoc />
    public async Task<PagedResult<SurveyedSessionDto>> GetPageAsync(PageRequest paging, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paging);

        var now = timeProvider.GetUtcNow();
        var page = await surveys.GetPageAsync(paging, cancellationToken);
        var surveyed = (await sessions.GetForEnrollmentsAsync(
            [.. page.Items.Select(survey => survey.TrainingSessionId)], cancellationToken)).ToDictionary(session => session.Id);

        return await page.Map(survey =>
        {
            var session = surveyed[survey.TrainingSessionId];
            return new SurveyedSessionDto
            {
                TrainingSessionId = session.Id.Value,
                TrainingId = session.TrainingId.Value,
                StartsAt = session.Occurrences.Min(occurrence => occurrence.Schedule.StartsAt),
                EndsAt = session.Occurrences.Max(occurrence => occurrence.Schedule.EndsAt),
                Feedback = FeedbackProjections.ToFeedbackDto(survey.ClosesAt, survey.Tally, now)
            };
        }).WithTitlesAsync(titles, cancellationToken);
    }
}
