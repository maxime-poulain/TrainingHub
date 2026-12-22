using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

namespace TrainingHub.Shared.Scheduling.Domain;

/// <summary>Private support prompts derived from the assigned trainer’s own retained sheets.</summary>
public static class AttendanceSupport
{
    /// <summary>Only a trainer-confirmed day with an absent participant needs a history read.</summary>
    public static bool HasConfirmedAbsences(this AttendanceSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return sheet.Outcome?.Kind == OccurrenceOutcome.GivenName
               && sheet.Entries.Any(entry => !entry.IsGuest && entry.Mark == AttendanceMark.Absent);
    }

    /// <summary>Identify the one sheet on which to offer support for each enrollment (ATT-28).</summary>
    public static IReadOnlySet<EnrollmentId> SecondAbsences(this AttendanceSheet sheet,
        IReadOnlyCollection<AttendanceSheet> history, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(history);
        if (!sheet.HasConfirmedAbsences() || ParticipantRetention.AttendanceExpired(sheet.Schedule.EndsAt, sheet.Outcome, now))
        {
            return new HashSet<EnrollmentId>();
        }

        // Two occurrences of one session cannot overlap. Only earlier days can contribute.
        var prior = history.Where(day => day.TrainingSessionId == sheet.TrainingSessionId
                                         && day.TrainerId == sheet.TrainerId
                                         && day.Schedule.StartsAt < sheet.Schedule.StartsAt
                                         && day.Outcome?.Kind == OccurrenceOutcome.GivenName
                                         && !ParticipantRetention.AttendanceExpired(day.Schedule.EndsAt, day.Outcome, now))
            .SelectMany(day => day.Entries)
            .Where(entry => !entry.IsGuest && entry.Mark == AttendanceMark.Absent)
            .CountBy(entry => entry.EnrollmentId)
            .ToDictionary();

        return sheet.Entries.Where(entry => !entry.IsGuest && entry.Mark == AttendanceMark.Absent && prior.GetValueOrDefault(entry.EnrollmentId) == 1)
            .Select(entry => entry.EnrollmentId).ToHashSet();
    }
}
