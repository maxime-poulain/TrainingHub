namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>Reads which colleagues a canceled session frees, when they are told (NOT-55).</summary>
/// <remarks>
/// The published fact carries primitives only (ADR 0024), so it cannot list their classes. A canceled session no
/// longer changes, so a late or repeated delivery reads what the cancellation decided.
/// </remarks>
public interface IFreedColleagueQuery
{
    /// <summary>Reads each colleague who was still to teach a class when the session was canceled.</summary>
    /// <param name="trainingSessionId">The canceled session.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>One entry for each colleague, or none if the session is not canceled or nobody held a class.</returns>
    Task<IReadOnlyList<FreedColleagueDto>> GetByTrainingSessionIdAsync(
        Guid trainingSessionId, CancellationToken cancellationToken = default);
}

/// <summary>A colleague freed by the cancellation of a session.</summary>
/// <param name="TrainerId">The colleague.</param>
/// <param name="Starts">When each class they were still to teach was to begin, soonest first.</param>
/// <param name="WasAskedBack">Whether the cancellation ended a request to give one of these classes back.</param>
public sealed record FreedColleagueDto(Guid TrainerId, IReadOnlyList<DateTimeOffset> Starts, bool WasAskedBack);
