using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.GetByOccurrence;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.AttendanceSheets.GetByOccurrence;

/// <summary>
/// Reads the attendance sheet of one occurrence of a session, and only if the caller is its trainer.
/// </summary>
/// <remarks>
/// Somebody else's session, an occurrence it does not have and a sheet nobody opened answer the
/// same <see langword="null"/> (ADR 0122). The entries live in one document column, so the sheet is
/// read whole and shaped in memory, through the projection the layered stack uses too, with the
/// names read from the accounts in one batch (ADR 0126).
/// </remarks>
/// <param name="schedulingDbContext">The Scheduling context, read and never written here.</param>
/// <param name="currentUserService">The caller, as a trainer.</param>
/// <param name="accountNames">Where a participant's name is read.</param>
/// <param name="timeProvider">The server clock for the recording window.</param>
public sealed class GetAttendanceSheetByTrainingOccurrenceIdQueryHandler(
    SchedulingDbContext schedulingDbContext,
    ICurrentUserService currentUserService,
    IAccountNameStore accountNames,
    TimeProvider timeProvider)
    : IQueryHandler<GetAttendanceSheetByTrainingOccurrenceIdQuery, AttendanceSheetDto?>
{
    /// <summary>
    /// Runs the query.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The sheet, or <see langword="null"/> when the caller has none for that occurrence.</returns>
    public async ValueTask<AttendanceSheetDto?> Handle(
        GetAttendanceSheetByTrainingOccurrenceIdQuery request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var trainingSessionId = TrainingSessionId.Create(request.TrainingSessionId);
        var trainingOccurrenceId = TrainingOccurrenceId.Create(request.TrainingOccurrenceId);
        var trainerId = TrainerId.Create(currentUserService.TrainerId);

        var isTheCallers = await schedulingDbContext.TrainingSessions
            .AnyAsync(session => session.Id == trainingSessionId && session.Occurrences.Any(
                item => item.Id == trainingOccurrenceId && (item.ReplacementTrainerId ?? session.TrainerId) == trainerId), cancellationToken);

        if (!isTheCallers)
        {
            return null;
        }

        var sheet = await schedulingDbContext.AttendanceSheets
            .AsNoTracking()
            .FirstOrDefaultAsync(
                candidate => candidate.TrainingOccurrenceId == trainingOccurrenceId
                             && candidate.TrainingSessionId == trainingSessionId,
                cancellationToken);

        if (sheet is null)
        {
            return null;
        }

        var enrollments = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .Where(enrollment => enrollment.TrainingSessionId == trainingSessionId
                                 && (enrollment.Status == EnrollmentStatus.Confirmed
                                     || enrollment.Status == EnrollmentStatus.Left
                                     || enrollment.Status == EnrollmentStatus.Canceled))
            .ToListAsync(cancellationToken);

        // Those who make up a class there belong to other sessions, and only this one names them here (ADR 0200).
        var guestIds = sheet.Guests();
        var guests = guestIds.Count == 0
            ? []
            : await schedulingDbContext.Enrollments.AsNoTracking()
                .Where(enrollment => guestIds.Contains(enrollment.Id))
                .ToListAsync(cancellationToken);

        var history = sheet.HasConfirmedAbsences()
            ? await schedulingDbContext.AttendanceSheets.AsNoTracking()
                .Where(day => day.TrainingSessionId == trainingSessionId)
                .ToListAsync(cancellationToken)
            : [];

        return await sheet.ToDtoAsync([.. enrollments, .. guests], history, accountNames, timeProvider.GetUtcNow(), cancellationToken);
    }
}
