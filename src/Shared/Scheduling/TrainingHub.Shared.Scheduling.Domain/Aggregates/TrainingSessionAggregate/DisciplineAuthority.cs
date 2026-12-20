using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>Discipline authority follows a confirmed teaching assignment, including gaps between its classes.</summary>
public static class DisciplineAuthority
{
    /// <summary>Only the responsible trainer retains authority outside a confirmed assignment.</summary>
    public static bool CanAct(TrainingSession session, TrainerId trainer, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(trainer);
        if (session.TrainerId == trainer)
        {
            return true;
        }

        return session.Status == TrainingSessionStatus.Published
            && session.Occurrences.Any(day => day.ReplacementTrainerId == trainer && day.Schedule.StartsAt <= now)
            && session.Occurrences.Any(day => day.ReplacementTrainerId == trainer && now < day.Schedule.EndsAt);
    }
}
