using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Lookup;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.AttendanceSheets.Lookup;

/// <summary>Reads one participant's marks directly from Scheduling.</summary>
public sealed class GetAttendanceMarksByParticipantIdQueryHandler(
    SchedulingDbContext schedulingDbContext,
    IAccountSearch accounts,
    ITrainingTitleQuery trainingTitles,
    TimeProvider timeProvider)
    : IQueryHandler<GetAttendanceMarksByParticipantIdQuery, PagedResult<ParticipantMarkDto>>
{
    /// <inheritdoc />
    public async ValueTask<PagedResult<ParticipantMarkDto>> Handle(
        GetAttendanceMarksByParticipantIdQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await schedulingDbContext.GetRecordedAsync([UserId.Create(request.ParticipantId)], cancellationToken)
            .ToParticipantMarksAsync(request.Paging, request.ParticipantId, accounts, trainingTitles,
                timeProvider.GetUtcNow(), cancellationToken);
    }
}
