using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.History;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.History;

/// <summary>Review the selected participant's sessions for an administrative decision.</summary>
public sealed class GetDisciplineCasesByParticipantIdQueryHandler(
    SchedulingDbContext schedulingDbContext,
    ITrainingTitleQuery trainingTitles,
    IExclusionRefundQuery exclusions,
    TimeProvider timeProvider,
    IAccountSearch accounts)
    : IQueryHandler<GetDisciplineCasesByParticipantIdQuery, PagedResult<DisciplineCaseDto>>
{
    /// <inheritdoc />
    public async ValueTask<PagedResult<DisciplineCaseDto>> Handle(
        GetDisciplineCasesByParticipantIdQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!await accounts.ExistsAsync(request.ParticipantId, cancellationToken))
        {
            return new([], request.Paging.Page, request.Paging.PageSize, 0);
        }

        var now = timeProvider.GetUtcNow();
        var page = await schedulingDbContext.ForDiscipline(UserId.Create(request.ParticipantId), now)
            .NewestFirst<Enrollment, EnrollmentId>()
            .ToPagedResultAsync(request.Paging, cancellationToken);

        var sessionIds = page.Items.Select(item => item.TrainingSessionId).Distinct().ToList();
        var sessions = await schedulingDbContext.TrainingSessions.AsNoTracking()
            .Where(session => sessionIds.Contains(session.Id))
            .ToListAsync(cancellationToken);

        return await page.ToDisciplineCasesAsync(sessions, trainingTitles, exclusions, now, cancellationToken);
    }
}
