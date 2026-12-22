using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Absences;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.AttendanceSheets.Absences;

/// <summary>Read only declarations on the caller's assigned occurrence.</summary>
public sealed class GetAbsenceReportsByOccurrenceQueryHandler(
    SchedulingDbContext context, ICurrentUserService caller, IAccountNameStore accounts, TimeProvider clock)
    : IQueryHandler<GetAbsenceReportsByOccurrenceQuery, PagedResult<AbsenceReportDto>?>
{
    /// <inheritdoc />
    public async ValueTask<PagedResult<AbsenceReportDto>?> Handle(
        GetAbsenceReportsByOccurrenceQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sessionId = TrainingSessionId.Create(request.TrainingSessionId);
        var session = await context.TrainingSessions.AsNoTracking().SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken);
        var day = AbsenceProjections.AssignedDay(session, TrainingOccurrenceId.Create(request.TrainingOccurrenceId),
            TrainerId.Create(caller.TrainerId));
        if (day is null)
        {
            return null;
        }

        var confirmed = await context.Enrollments.AsNoTracking()
            .Where(item => item.TrainingSessionId == sessionId && item.Status == EnrollmentStatus.Confirmed)
            .ToListAsync(cancellationToken);
        return await AbsenceProjections.ReportsAsync(sessionId, day, confirmed, accounts, clock.GetUtcNow(), request.Paging, cancellationToken);
    }
}
