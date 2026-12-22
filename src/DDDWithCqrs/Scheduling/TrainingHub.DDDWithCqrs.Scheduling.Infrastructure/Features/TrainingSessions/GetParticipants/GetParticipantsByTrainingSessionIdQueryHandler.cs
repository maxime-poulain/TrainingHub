using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetParticipants;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.TrainingSessions.GetParticipants;

/// <summary>
/// Reads one page of the participants of one session, newest first, and only if the caller is its trainer.
/// </summary>
/// <remarks>
/// Somebody else's session is not found (ADR 0122). The names are read from the accounts in one
/// batch, through the projection the layered stack uses too (ADR 0127).
/// </remarks>
/// <param name="schedulingDbContext">The Scheduling context, read and never written here.</param>
/// <param name="currentUserService">The caller, as a trainer.</param>
/// <param name="accountNames">Where a participant's name is read.</param>
/// <param name="timeProvider">The clock for enrollment retention.</param>
/// <param name="titles">Names the session on the document.</param>
/// <param name="exclusions">Reads refunds for a roster page.</param>
public sealed class GetParticipantsByTrainingSessionIdQueryHandler(
    SchedulingDbContext schedulingDbContext,
    ICurrentUserService currentUserService,
    IAccountNameStore accountNames,
    TimeProvider timeProvider,
    ITrainingTitleQuery titles,
    IExclusionRefundQuery exclusions)
    : IQueryHandler<GetParticipantsByTrainingSessionIdQuery, PagedResult<SessionParticipantDto>?>
{
    /// <summary>
    /// Runs the query.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The page, or <see langword="null"/> when the caller has no such session.</returns>
    public async ValueTask<PagedResult<SessionParticipantDto>?> Handle(
        GetParticipantsByTrainingSessionIdQuery request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = timeProvider.GetUtcNow();

        var trainingSessionId = TrainingSessionId.Create(request.TrainingSessionId);
        var trainerId = TrainerId.Create(currentUserService.TrainerId);

        var ownedSession = await schedulingDbContext.TrainingSessions.AsNoTracking()
            .SingleOrDefaultAsync(session => session.Id == trainingSessionId, cancellationToken);

        if (ownedSession is null || !DisciplineAuthority.CanAct(ownedSession, trainerId, now))
        {
            return null;
        }

        var enrollments = await schedulingDbContext.VisibleEnrollments(now)
            .AsNoTracking()
            .Where(enrollment => enrollment.TrainingSessionId == trainingSessionId
                                 && (enrollment.Status == EnrollmentStatus.Confirmed
                                     || enrollment.Status == EnrollmentStatus.Excluded
                                     || enrollment.Status == EnrollmentStatus.Canceled))
            .NewestFirst<Enrollment, EnrollmentId>()
            .ToPagedResultAsync(request.Paging, cancellationToken);

        return await enrollments.ToParticipantsAsync(accountNames, ownedSession, trainerId, titles, exclusions, now, cancellationToken);
    }
}
