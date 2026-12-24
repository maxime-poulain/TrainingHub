using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>Reads from a session what freezes part of it although nobody ever enrolled (SES-17).</summary>
public static class SessionFreezes
{
    /// <summary>
    /// Whether a place is taken in one of its occurrences for a participant of another session, or held
    /// while they answer, although nobody ever enrolled in the session itself (ENR-83, ENR-100).
    /// </summary>
    /// <param name="session">The session, as last read.</param>
    public static bool HasGuest(TrainingSessionHttpResponse session)
    {
        ArgumentNullException.ThrowIfNull(session);

        return !session.EnrollmentHasBegun
            && session.Occurrences.Any(occurrence => occurrence.OnsiteSeatsTaken + occurrence.RemoteSeatsTaken > 0);
    }

    /// <summary>Whether one of its occurrences was ever moved elsewhere, even if it was moved back since (SES-29).</summary>
    /// <param name="session">The session, as last read.</param>
    public static bool HasMovedOccurrence(TrainingSessionHttpResponse session)
    {
        ArgumentNullException.ThrowIfNull(session);

        return session.Occurrences.Any(occurrence => occurrence.VenueChanges.Count > 0);
    }
}
