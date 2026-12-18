using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

/// <summary>
/// Reads and writes attendance sheets through EF Core.
/// </summary>
public sealed class AttendanceSheetRepository(SchedulingDbContext schedulingDbContext) : IAttendanceSheetRepository
{
    /// <inheritdoc />
    public async Task<AttendanceSheet?> GetByOccurrenceAsync(
        TrainingOccurrenceId trainingOccurrenceId,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.AttendanceSheets
            .FirstOrDefaultAsync(sheet => sheet.TrainingOccurrenceId == trainingOccurrenceId, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<AttendanceSheet>> GetBySessionAsync(
        TrainingSessionId trainingSessionId,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.AttendanceSheets
            .Where(sheet => sheet.TrainingSessionId == trainingSessionId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyCollection<TrainingOccurrenceId>> GetOccurrencesWithAnOutcomeAsync(
        IReadOnlyCollection<TrainingOccurrenceId> trainingOccurrenceIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainingOccurrenceIds);

        return await schedulingDbContext.AttendanceSheets
            .Where(sheet => sheet.Outcome != null && trainingOccurrenceIds.Contains(sheet.TrainingOccurrenceId))
            .Select(sheet => sheet.TrainingOccurrenceId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AttendanceSheet>> GetWithoutOutcomeEndedBeforeAsync(
        DateTimeOffset endedBefore,
        int count,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.AttendanceSheets
            .Where(sheet => sheet.Outcome == null && sheet.Schedule.EndsAt <= endedBefore)
            .OrderBy(sheet => sheet.Schedule.EndsAt)
            .Take(count)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public void Add(AttendanceSheet attendanceSheet) => schedulingDbContext.AttendanceSheets.Add(attendanceSheet);

    /// <inheritdoc />
    public void Update(AttendanceSheet attendanceSheet) => schedulingDbContext.MarkRootAsChanged(attendanceSheet);
}
