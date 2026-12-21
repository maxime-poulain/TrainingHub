using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain;

/// <summary>Participant records expire independently of the next cleanup run.</summary>
public static class ParticipantRetention
{
    /// <summary>Calendar months after the enrollment ends.</summary>
    public const int EnrollmentMonths = 24;

    /// <summary>Calendar months during which marks and their corrections remain available.</summary>
    public const int AttendanceMonths = 24;

    /// <summary>Calendar months during which grades, private observations and outcome notes remain available.</summary>
    public const int EvaluationMonths = 12;

    /// <summary>Calendar months during which trainers may read a refusal and its explanation.</summary>
    public const int RefusalMonths = 12;

    /// <summary>Only a year of exclusion decisions can contribute to another trainer's alert.</summary>
    public const int ExclusionMonths = 12;

    /// <summary>
    /// Days after the operational window of <see cref="EnrollmentMonths"/> closes before an enrollment
    /// is unlinked from its participant (RET-04, ADR 0184).
    /// </summary>
    public const int UnlinkingGraceDays = 31;

    /// <summary>Whether the motive has expired, independently of the enrollment itself.</summary>
    public static bool RefusalExpired(DateTimeOffset refusedAt, DateTimeOffset now)
        => now >= refusedAt.ToUniversalTime().AddMonths(RefusalMonths);

    /// <summary>Whether the operational enrollment has reached its deadline.</summary>
    public static bool EnrollmentExpired(DateTimeOffset endedAt, DateTimeOffset now)
        => now >= endedAt.ToUniversalTime().AddMonths(EnrollmentMonths);

    /// <summary>
    /// Whether the enrollment's operational window and the grace after it have passed, so its
    /// participant is due to be unlinked. The months follow <see cref="EnrollmentExpired"/>, leap day included.
    /// </summary>
    public static bool UnlinkingDue(DateTimeOffset endedAt, DateTimeOffset now)
        => now >= endedAt.ToUniversalTime().AddMonths(EnrollmentMonths).AddDays(UnlinkingGraceDays);

    /// <summary>Whether an occurrence's marks and correction history have expired.</summary>
    public static bool AttendanceExpired(DateTimeOffset endsAt, OccurrenceOutcome? outcome, DateTimeOffset now)
        => now >= EndInUtc(endsAt, outcome).AddMonths(AttendanceMonths);

    /// <summary>Whether all revisions of an evaluation and the occurrence's private notes have expired.</summary>
    public static bool EvaluationExpired(DateTimeOffset endsAt, OccurrenceOutcome? outcome, DateTimeOffset now)
        => now >= EndInUtc(endsAt, outcome).AddMonths(EvaluationMonths);

    /// <summary>Whether this sheet still holds any data due for removal.</summary>
    public static bool NeedsCleanup(AttendanceSheet sheet, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (!EvaluationExpired(sheet.Schedule.EndsAt, sheet.Outcome, now))
        {
            return false;
        }

        return sheet.Evaluations.Count > 0
            || sheet.Outcome?.Note is not null
            || (sheet.Entries.Count > 0 && AttendanceExpired(sheet.Schedule.EndsAt, sheet.Outcome, now))
            || sheet.Entries.Any(entry => entry.Observations.Count > 0);
    }

    private static DateTimeOffset EndInUtc(DateTimeOffset endsAt, OccurrenceOutcome? outcome)
        => (outcome is { Kind: OccurrenceOutcome.InterruptedName } ? outcome.RecordedAt : endsAt).ToUniversalTime();
}
