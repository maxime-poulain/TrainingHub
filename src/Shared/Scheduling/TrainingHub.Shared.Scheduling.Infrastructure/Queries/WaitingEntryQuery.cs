using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Checks ownership and both exclusive deadlines in the database on every read.</summary>
public sealed class WaitingEntryQuery(SchedulingDbContext schedulingDbContext) : IWaitingEntryQuery
{
    /// <inheritdoc />
    public async Task<WaitingEntryDto?> GetAsync(
        Guid trainingSessionId, Guid memberId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var id = TrainingSessionId.Create(trainingSessionId);
        var member = UserId.Create(memberId);
        return await schedulingDbContext.TrainingSessions.AsNoTracking()
            .Where(session => session.Id == id && session.Status == TrainingSessionStatus.Published
                              && !session.KeptForItsParticipants && session.EnrollmentPeriod != null
                              && session.EnrollmentPeriod.OpensAt <= now && session.EnrollmentPeriod.ClosesAt > now)
            .SelectMany(session => session.WaitingEntries
                    .Where(entry => entry.Member == member && (entry.ExpiresAt == null || entry.ExpiresAt > now)),
                (session, entry) => new WaitingEntryDto
                {
                    Id = entry.Id.Value,
                    TrainingId = session.TrainingId.Value,
                    ExpiresAt = entry.ExpiresAt,
                    AmountIncludingVat = Total(session.Price!),
                    Occurrences = session.Occurrences.OrderBy(item => item.Schedule.StartsAt)
                        .Select(item => new SessionOccurrenceDto
                        {
                            StartsAt = item.Schedule.StartsAt,
                            EndsAt = item.Schedule.EndsAt,
                            Postponed = item.PostponedAt != null
                        }).ToList()
                })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private static decimal Total(Price price) => price.AmountIncludingVat;
}
