using TrainingHub.Shared.Application.Notifications;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>Reads the delivery of a canceled session when its participants are told.</summary>
public interface ISessionCancellationDeliveryQuery
{
    /// <summary>Reads the venue name and remote mode, without access details.</summary>
    /// <param name="trainingSessionId">The canceled session.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>The delivery for the notice, or <see langword="null"/> if unavailable.</returns>
    Task<SessionCancellationDelivery?> GetByTrainingSessionIdAsync(
        Guid trainingSessionId, CancellationToken cancellationToken = default);
}
