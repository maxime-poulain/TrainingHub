using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>Decides which day tickets can lead to a trainer's attendance sheet (ATT-15, ATT-23).</summary>
public static class AttendanceAccess
{
    /// <summary>A sitting moved after it began can have a sheet before the replacement starts.</summary>
    public static bool HasBegun(TrainingSessionHttpResponse session, TrainingOccurrenceHttpResponse day, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(day);

        if (day.Postponed)
        {
            return false;
        }

        var firstStart = day.Reschedules.FirstOrDefault(move => move.PostponedAt is null && move.RescheduledAt >= move.PreviousStartsAt)
            ?.PreviousStartsAt ?? day.StartsAt;
        return firstStart <= now && (session.Status switch
        {
            "Published" or "Completed" => true,
            "Canceled" => session.Cancellation?.CanceledAt >= firstStart,
            _ => false
        });
    }
}
