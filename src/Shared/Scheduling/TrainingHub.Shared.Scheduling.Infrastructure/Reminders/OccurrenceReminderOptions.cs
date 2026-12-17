namespace TrainingHub.Shared.Scheduling.Infrastructure.Reminders;

/// <summary>
/// How often a host looks for the reminders owed, how many it settles in one transaction, and how
/// long before an occurrence its reminder is owed (ADR 0140).
/// </summary>
public sealed class OccurrenceReminderOptions
{
    /// <summary>The configuration section these options bind to.</summary>
    public const string SectionName = "OccurrenceReminder";

    /// <summary>How long the worker sleeps between two looks.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>The most reminders settled in one transaction.</summary>
    public int BatchSize { get; set; } = 100;

    /// <summary>
    /// How long before an occurrence starts its reminder is owed: a length of time, counted on the
    /// instant, so it is the same twenty-four hours on the day the clocks change.
    /// </summary>
    public TimeSpan LeadTime { get; set; } = TimeSpan.FromHours(24);
}
