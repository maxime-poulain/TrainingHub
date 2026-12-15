using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetByCurrentParticipant;
using TrainingHub.Shared;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.GetByCurrentParticipant;

/// <summary>
/// Reads one page of the caller's enrollments, newest first, columns projected.
/// </summary>
/// <param name="schedulingDbContext">The Scheduling context, read and never written here.</param>
/// <param name="currentUserService">The caller.</param>
public sealed class GetEnrollmentsByCurrentParticipantQueryHandler(
    SchedulingDbContext schedulingDbContext,
    ICurrentUserService currentUserService)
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

        var participant = UserId.Create(currentUserService.UserId);

        return await schedulingDbContext.Enrollments
            .Where(enrollment => enrollment.Participant == participant)
            .NewestFirst<Enrollment, EnrollmentId>()
            .ToPagedResultAsync(EnrollmentProjections.ToDtoExpression, request.Paging, cancellationToken);
    }
}
