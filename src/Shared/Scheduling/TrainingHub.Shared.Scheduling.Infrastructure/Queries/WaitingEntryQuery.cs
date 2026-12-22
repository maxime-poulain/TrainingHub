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
                              && session.EnrollmentPeriod.OpensAt <= now)
            .SelectMany(session => session.WaitingEntries, (session, entry) => new { session, entry })
            .Where(pair => pair.entry.Member == member && (pair.entry.ExpiresAt == null || pair.entry.ExpiresAt > now)
                        && (pair.session.EnrollmentPeriod!.ClosesAt > now ||
                            (pair.entry.ExpiresAt > now && pair.session.LateApprovals.Any(item => item.OfferId == pair.entry.Id)
                                && pair.session.Occurrences.Any(day => day.PostponedAt == null)
                                && pair.session.Occurrences.All(day => day.PostponedAt != null || day.Schedule.StartsAt > now))))
            .Select(pair => new WaitingEntryDto
            {
                Id = pair.entry.Id.Value,
                TrainingId = pair.session.TrainingId.Value,
                ExpiresAt = pair.entry.ExpiresAt,
                LateInvitation = pair.session.LateApprovals.Any(item => item.OfferId == pair.entry.Id),
                Remote = pair.session.LateApprovals.Any(item => item.OfferId == pair.entry.Id && item.Seat == DeliveryChoice.Remote),
                AmountIncludingVat = Total(pair.session.Price!),
                Occurrences = pair.session.Occurrences.OrderBy(item => item.Schedule.StartsAt)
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
