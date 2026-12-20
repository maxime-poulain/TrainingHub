namespace TrainingHub.Shared.Scheduling.Infrastructure.Retention;

/// <summary>Operational controls for the nightly review. Business deadlines do not depend on these settings.</summary>
public sealed class ParticipantRetentionOptions
{
    /// <summary>The shared configuration section for both API hosts.</summary>
    public const string SectionName = "ParticipantRetention";

    /// <summary>The UTC hour at which to start a pass.</summary>
    public int HourUtc { get; set; } = 2;

    /// <summary>Maximum number of sheets loaded in a single scope.</summary>
    public int BatchSize { get; set; } = 50;

    /// <summary>Only report counts until the deployment owner approves cleanup of historical data.</summary>
    public bool ReportOnly { get; set; } = true;

    /// <summary>Session identifiers under review. A hold prevents deletion without granting read access.</summary>
    public Guid[] HeldSessionIds { get; set; } = [];
}
