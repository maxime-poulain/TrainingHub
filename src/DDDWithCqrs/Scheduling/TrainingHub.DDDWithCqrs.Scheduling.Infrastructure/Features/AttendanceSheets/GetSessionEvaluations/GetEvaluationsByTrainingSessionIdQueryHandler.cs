using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.GetSessionEvaluations;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.AttendanceSheets.GetSessionEvaluations;

/// <summary>
/// Reads the evaluation register of one session, and only if the caller is its trainer.
/// </summary>
/// <remarks>
/// Only a missing session or another trainer's session answers <see langword="null"/> (ADR 0122). The entries live in one document column, so the sheet is
/// read whole and shaped in memory, through the projection the layered stack uses too, with the
/// names read from the accounts in one batch (ADR 0126).
/// </remarks>
/// <param name="schedulingDbContext">The Scheduling context, read and never written here.</param>
/// <param name="currentUserService">The caller, as a trainer.</param>
/// <param name="accountNames">Where a participant's name is read.</param>
/// <param name="timeProvider">The clock shared by the register.</param>
public sealed class GetEvaluationsByTrainingSessionIdQueryHandler(
    SchedulingDbContext schedulingDbContext,
    ICurrentUserService currentUserService,
    IAccountNameStore accountNames,
    TimeProvider timeProvider)
    : IQueryHandler<GetEvaluationsByTrainingSessionIdQuery, SessionEvaluationsDto?>
{
    /// <summary>
    /// Runs the query.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The session register or null for a session the caller does not own.</returns>
    public async ValueTask<SessionEvaluationsDto?> Handle(
        GetEvaluationsByTrainingSessionIdQuery request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var trainingSessionId = TrainingSessionId.Create(request.TrainingSessionId);
        var trainerId = TrainerId.Create(currentUserService.TrainerId);
        var status = await schedulingDbContext.TrainingSessions
            .Where(session => session.Id == trainingSessionId && (session.TrainerId == trainerId
                || session.Occurrences.Any(item => item.ReplacementTrainerId == trainerId)))
            .Select(session => session.Status)
            .SingleOrDefaultAsync(cancellationToken);
        if (status is null)
        {
            return null;
        }

        var sheets = await schedulingDbContext.AttendanceSheets.AsNoTracking()
            .Where(sheet => sheet.TrainingSessionId == trainingSessionId && sheet.TrainerId == trainerId)
            .ToListAsync(cancellationToken);

        var enrollments = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .Where(enrollment => enrollment.TrainingSessionId == trainingSessionId
                                 && (enrollment.Status == EnrollmentStatus.Confirmed
                                     || enrollment.Status == EnrollmentStatus.Left
                                     || enrollment.Status == EnrollmentStatus.Canceled))
            .ToListAsync(cancellationToken);

        return await sheets.ToEvaluationsAsync(enrollments, status, accountNames, timeProvider.GetUtcNow(), cancellationToken);
    }
}
