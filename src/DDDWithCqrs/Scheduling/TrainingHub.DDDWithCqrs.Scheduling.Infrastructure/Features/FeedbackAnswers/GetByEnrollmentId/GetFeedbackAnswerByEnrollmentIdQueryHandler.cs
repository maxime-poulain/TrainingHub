using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.GetByEnrollmentId;
using TrainingHub.Shared;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.FeedbackAnswers.GetByEnrollmentId;

/// <summary>
/// Reads back the answer the caller gave.
/// </summary>
/// <remarks>
/// The enrollment says whose answer it is, so this read never touches the author (ADR 0220). The clause is part
/// of the query, so an answer of somebody else's is not found rather than read and refused (ADR 0122).
/// </remarks>
public sealed class GetFeedbackAnswerByEnrollmentIdQueryHandler(
    SchedulingDbContext schedulingDbContext, ICurrentUserService currentUserService, TimeProvider timeProvider)
    : IQueryHandler<GetFeedbackAnswerByEnrollmentIdQuery, FeedbackAnswerDto?>
{
    /// <summary>
    /// Runs the query.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The answer, or <see langword="null"/> when the caller gave none from such an enrollment.</returns>
    public async ValueTask<FeedbackAnswerDto?> Handle(
        GetFeedbackAnswerByEnrollmentIdQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();
        var enrollmentId = EnrollmentId.Create(request.EnrollmentId);
        var participant = UserId.Create(currentUserService.UserId);

        return await schedulingDbContext.FeedbackAnswers
            .AsNoTracking()
            .Where(answer => answer.EnrollmentId == enrollmentId
                && schedulingDbContext.Enrollments.Any(enrollment =>
                    enrollment.Id == enrollmentId && enrollment.Participant == participant))
            .Join(schedulingDbContext.FeedbackSurveys,
                answer => answer.TrainingSessionId, survey => survey.TrainingSessionId,
                (answer, survey) => FeedbackProjections.ToAnswerDto(answer, survey, now))
            .FirstOrDefaultAsync(cancellationToken);
    }
}
