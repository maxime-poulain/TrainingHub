namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>
/// Reads a session's remote room as it is now, for the notice that tells its participants it
/// changed (ADR 0139).
/// </summary>
/// <remarks>
/// Read when the notice is sent rather than carried by the fact, so a second change made meanwhile
/// is the one announced, and the outbox never holds a meeting's address. A read port rather than a
/// repository question, because a consumer of a fact reads no aggregate.
/// </remarks>
public interface IRemoteRoomQuery
{
    /// <summary>
    /// Reads the remote room of a published session.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>
    /// The room and when the session's last scheduled occurrence ends, or <see langword="null"/> when the
    /// session is not published, has no remote room or has no occurrence left with a date (ADR 0186).
    /// </returns>
    Task<RemoteRoomDto?> GetByTrainingSessionIdAsync(Guid trainingSessionId, CancellationToken cancellationToken = default);
}

/// <summary>
/// A session's remote room, as a notice tells it.
/// </summary>
/// <param name="Url">The room's address.</param>
/// <param name="Instructions">What to know before joining it, or <see langword="null"/>.</param>
/// <param name="EndsAt">When the session's last scheduled occurrence ends; after it, nobody has to join.</param>
public sealed record RemoteRoomDto(string Url, string? Instructions, DateTimeOffset EndsAt);
