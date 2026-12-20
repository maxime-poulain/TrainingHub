namespace TrainingHub.Shared.Scheduling.Infrastructure.Settlements;

/// <summary>
/// How often the occurrences nobody attested are presumed and the settled sessions are completed, and how
/// many at a time.
/// </summary>
/// <remarks>
/// Bound from the <c>AttendanceSettlement</c> configuration section and validated at start-up, in the
/// mold of the settlement of enrollments (ADR 0121). A minute is honest for a rule judged in days,
/// and the integration suites shrink the interval to milliseconds without touching the default.
/// </remarks>
public sealed class AttendanceSettlementOptions
{
    /// <summary>The configuration section the options bind from.</summary>
    public const string SectionName = "AttendanceSettlement";

    /// <summary>How long the worker sleeps between polls once nothing more is due.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>How many sheets, then how many sessions, one batch settles, and commits, at most.</summary>
    public int BatchSize { get; set; } = 50;
}
