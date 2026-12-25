using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetByCurrentParticipant;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.GetByCurrentParticipant;

/// <summary>
/// Reads one page of the caller's enrollments, newest first, columns projected, each with the session
/// it is for and its training's title (ADR 0128).
/// </summary>
/// <param name="schedulingDbContext">The Scheduling context, read and never written here.</param>
/// <param name="currentUserService">The caller.</param>
/// <param name="trainingTitles">What the Catalog calls a training.</param>
/// <param name="trainingOffers">Which trainings anybody can still open in the catalog (ADR 0185).</param>
/// <param name="trainerPages">Which refusing trainers still have a public page (ADR 0208).</param>
/// <param name="exclusions">Exclusion refunds for the participant.</param>
/// <param name="refunds">Refunds after cancellation or completion.</param>
/// <param name="feedback">The surveys that invite the participant or have their answer (ADR 0220).</param>
/// <param name="timeProvider">The clock for enrollment activity and access.</param>
public sealed class GetEnrollmentsByCurrentParticipantQueryHandler(
    SchedulingDbContext schedulingDbContext,
    ICurrentUserService currentUserService,
    ITrainingTitleQuery trainingTitles,
    ITrainingOfferQuery trainingOffers,
    ITrainerPublicPageQuery trainerPages,
    IExclusionRefundQuery exclusions,
    IEnrollmentRefundQuery refunds,
    IFeedbackInvitationQuery feedback,
    TimeProvider timeProvider)
    : IQueryHandler<GetEnrollmentsByCurrentParticipantQuery, PagedResult<EnrollmentDto>>
{
    /// <summary>
    /// Runs the query.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The page.</returns>
    public async ValueTask<PagedResult<EnrollmentDto>> Handle(
        GetEnrollmentsByCurrentParticipantQuery request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = timeProvider.GetUtcNow();

        var participant = UserId.Create(currentUserService.UserId);

        var page = await schedulingDbContext.VisibleEnrollments(now)
            .Where(enrollment => enrollment.Participant == participant)
            .NewestFirst<Enrollment, EnrollmentId>()
            .ToPagedResultAsync(EnrollmentProjections.ToDtoExpression, request.Paging, cancellationToken);

        var sessionIds = page.Items.Select(enrollment => TrainingSessionId.Create(enrollment.TrainingSessionId)).Distinct().ToList();
        var sessions = await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .Where(session => sessionIds.Contains(session.Id))
            .Select(EnrollmentSessionProjections.ToEnrollmentSessionDtoExpression)
            .ToListAsync(cancellationToken);

        var detailed = await page.WithSessionsAsync(
            sessions.ToDictionary(session => session.Id), trainingTitles, trainingOffers, trainerPages, refunds, exclusions, now,
            cancellationToken);

        return await detailed.WithFeedbackAsync(feedback, now, cancellationToken);
    }
}
