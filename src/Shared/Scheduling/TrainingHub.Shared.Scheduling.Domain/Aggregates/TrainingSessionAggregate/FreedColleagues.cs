using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>Whom the cancellation of a session frees, besides its own trainer (NOT-55).</summary>
/// <remarks>A canceled session no longer changes, so the answers are the same whenever they are asked.</remarks>
public static class FreedColleagues
{
    /// <summary>
    /// The classes a colleague was still to teach when the session was canceled, soonest first.
    /// </summary>
    /// <remarks>
    /// A class that had begun is left out: its colleague was already there. So is one given up or postponed, which
    /// nobody holds.
    /// </remarks>
    /// <param name="session">The session.</param>
    /// <returns>The classes, or none while the session is not canceled.</returns>
    public static IReadOnlyList<TrainingOccurrence> ClassesTheyWereToTeach(TrainingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        return session.Cancellation is { } cancellation
            ? [.. session.Occurrences
                .Where(item => item.ReplacementTrainerId is not null && item.Schedule.StartsAt > cancellation.CanceledAt)
                .OrderBy(item => item.Schedule.StartsAt)]
            : [];
    }

    /// <summary>
    /// Whether the cancellation ended a request to give that class back, which its colleague no longer has to answer.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="id">The class.</param>
    /// <returns><see langword="true"/> if the request was still unanswered when the session was canceled.</returns>
    public static bool WereAskedBack(TrainingSession session, TrainingOccurrenceId id)
    {
        ArgumentNullException.ThrowIfNull(session);

        return session.Cancellation is { } cancellation
            && session.Replacements.Any(item => item.Outcome == ReplacementOutcome.ReturnWithdrawn.Name
                && item.AnsweredAt == cancellation.CanceledAt && item.Selection.Contains(id));
    }
}
