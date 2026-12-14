namespace TrainingHub.Shared.Scheduling.Infrastructure.Settlements;

/// <summary>
/// How often the sessions whose enrollment has closed are held to their minimum, and how many at a
/// time.
/// </summary>
/// <remarks>
/// Bound from the <c>EnrollmentSettlement</c> configuration section and validated at start-up, in
/// the mold of the outbox's options (ADR 0033). A minute is honest for a rule judged in days: a
/// session closing at six is canceled by one past six, and the integration suites shrink the
/// interval to milliseconds without touching the default (ADR 0121).
/// </remarks>
public sealed class EnrollmentSettlementOptions
{
    /// <summary>The configuration section the options bind from.</summary>
    public const string SectionName = "EnrollmentSettlement";

    /// <summary>How long the worker sleeps between polls once nothing more is due.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>How many sessions one batch settles, and commits, at most.</summary>
    public int BatchSize { get; set; } = 50;
}
