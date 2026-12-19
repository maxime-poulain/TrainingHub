using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <inheritdoc />
public sealed class SessionCancellationDeliveryQuery(SchedulingDbContext schedulingDbContext)
    : ISessionCancellationDeliveryQuery
{
    /// <inheritdoc />
    public async Task<SessionCancellationDelivery?> GetByTrainingSessionIdAsync(
        Guid trainingSessionId, CancellationToken cancellationToken = default)
    {
        var id = TrainingSessionId.Create(trainingSessionId);
        var delivery = await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .Where(session => session.Id == id && session.Status == TrainingSessionStatus.Canceled)
            .Select(session => session.Delivery)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (delivery is null)
        {
            return null;
        }

        if (delivery.Mode == DeliveryMode.Remote)
        {
            return new SessionCancellationDelivery(null, true);
        }

        return delivery.Location?.VenueName?.Value is { } venue
            ? new SessionCancellationDelivery(venue, delivery.Mode == DeliveryMode.Hybrid)
            : null;
    }
}
