using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Reminders;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Reminders;

/// <summary>
/// The follow-up ledger over Scheduling's own tables, and the check made again at delivery
/// (ADR 0197).
/// </summary>
public sealed class PendingDateLedger(SchedulingDbContext schedulingDbContext) : IPendingDateLedger, IPendingDateQuery
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<DuePendingDate>> GetDueAsync(
        DateTimeOffset postponedBy, DateTimeOffset remindedBy, int count, CancellationToken cancellationToken = default)
    {
        var due =
            from session in schedulingDbContext.TrainingSessions
            where session.Status == TrainingSessionStatus.Published
            from occurrence in session.Occurrences
            where occurrence.PostponedAt != null && occurrence.PostponedAt <= postponedBy
            let reminded = schedulingDbContext.PendingDateFollowUps.Any(line =>
                line.TrainingOccurrenceId == occurrence.Id && line.PostponedAt == occurrence.PostponedAt && !line.Escalated)
            where !reminded
                  || (schedulingDbContext.PendingDateFollowUps.Any(line =>
                          line.TrainingOccurrenceId == occurrence.Id && line.PostponedAt == occurrence.PostponedAt
                          && !line.Escalated && line.RecordedOn <= remindedBy)
                      && !schedulingDbContext.PendingDateFollowUps.Any(line =>
                          line.TrainingOccurrenceId == occurrence.Id && line.PostponedAt == occurrence.PostponedAt && line.Escalated))
            orderby occurrence.PostponedAt, occurrence.Id
            select new
            {
                SessionId = session.Id,
                OccurrenceId = occurrence.Id,
                session.TrainingId,
                session.TrainerId,
                occurrence.Schedule.StartsAt,
                occurrence.PostponedAt,
                Escalated = reminded
            };

        var rows = await due.AsNoTracking().Take(count).ToListAsync(cancellationToken).ConfigureAwait(false);

        return rows.ConvertAll(row => new DuePendingDate(
            row.SessionId.Value, row.OccurrenceId.Value, row.TrainingId.Value, row.TrainerId.Value,
            row.StartsAt, row.PostponedAt!.Value, row.Escalated));
    }

    /// <inheritdoc />
    public void Record(DuePendingDate pending, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(pending);

        schedulingDbContext.PendingDateFollowUps.Add(new PendingDateFollowUp(
            TrainingOccurrenceId.Create(pending.TrainingOccurrenceId), pending.PostponedAt, pending.Escalated, now));
    }

    /// <inheritdoc />
    public Task<bool> IsPendingAsync(
        Guid trainingSessionId, Guid trainingOccurrenceId, DateTimeOffset postponedAt, CancellationToken cancellationToken = default)
    {
        var sessionId = TrainingSessionId.Create(trainingSessionId);
        var occurrenceId = TrainingOccurrenceId.Create(trainingOccurrenceId);

        return schedulingDbContext.TrainingSessions.AsNoTracking().AnyAsync(
            session => session.Id == sessionId
                       && session.Status == TrainingSessionStatus.Published
                       && session.Occurrences.Any(day => day.Id == occurrenceId && day.PostponedAt == postponedAt),
            cancellationToken);
    }
}
