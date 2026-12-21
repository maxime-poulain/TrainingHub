using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Offer;

/// <summary>
/// Which sessions of a training are offered to anybody, and in which order — defined once for the
/// repository of the layered stack and the query handler of the CQRS stack (ADR 0128).
/// </summary>
/// <remarks>
/// <para>
/// Offered means a member could enroll now or later without the session changing: published, not
/// kept for the participants it already has (ADR 0118), and its enrollment not closed. A session
/// whose enrollment has not opened yet is offered too, with the instant it opens, so a visitor
/// learns of it before the first seat can be taken.
/// </para>
/// <para>
/// The order is the second one an aggregate is paged in, and it is argued rather than borrowed.
/// Newest first, the order of every other list (ADR 0001), answers "what was added lately"; a
/// visitor choosing a session asks "which one must I decide on first", and that is the session
/// whose enrollment closes soonest. The close is a column of the session's own row, so the order
/// costs no join, and the identifier settles every tie, for the reason ADR 0001 gives.
/// </para>
/// </remarks>
public static class OfferedSessions
{
    /// <summary>
    /// Keeps the sessions of a training that are offered at an instant, the enrollment closing
    /// soonest first, ties broken by identifier.
    /// </summary>
    /// <param name="sessions">The sessions to choose from.</param>
    /// <param name="trainingId">The training.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>The offered sessions, in a total order a page can be cut from.</returns>
    public static IOrderedQueryable<TrainingSession> OfferedFor(
        this IQueryable<TrainingSession> sessions,
        TrainingId trainingId,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(trainingId);

        return sessions
            .Where(session => session.TrainingId == trainingId
                              && session.Status == TrainingSessionStatus.Published
                              && !session.KeptForItsParticipants
                              && !session.Occurrences.Any(day => day.PostponedAt != null)
                              && session.EnrollmentPeriod != null
                              && session.EnrollmentPeriod.ClosesAt > now)
            .OrderBy(session => session.EnrollmentPeriod!.ClosesAt)
            .ThenBy(session => session.Id);
    }
}
