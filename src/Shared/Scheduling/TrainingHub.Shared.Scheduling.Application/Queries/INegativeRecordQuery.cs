namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>Only the count of qualifying entries may reach the trainer's alert (ENR-39).</summary>
public interface INegativeRecordQuery
{
    /// <summary>Count entries in other sessions that qualified at enrollment and still qualify now.</summary>
    Task<int> CountAsync(Guid enrollmentId, Guid participantId, DateTimeOffset now, CancellationToken cancellationToken);
}
