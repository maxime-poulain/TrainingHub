namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>Observations for one enrollment, independent of the printable statement.</summary>
public sealed record ParticipationSummaryDto
{
    /// <summary>Marked present.</summary>
    public required int Present { get; init; }

    /// <summary>Marked late, counted separately from present.</summary>
    public required int Late { get; init; }

    /// <summary>Marked absent on an occurrence that was not called off.</summary>
    public required int Absent { get; init; }

    /// <summary>
    /// Absences caught up on in another session, each counted once and still counted as absent (ADR 0200).
    /// </summary>
    public int MadeUp { get; init; }

    /// <summary>Past or interrupted occurrences without a retained mark.</summary>
    public required int Unknown { get; init; }

    /// <summary>Occurrences declared not given or canceled before the start.</summary>
    public required int Undelivered { get; init; }

    /// <summary>Upcoming, ongoing or postponed occurrences without a mark.</summary>
    public required int Pending { get; init; }

    /// <summary>Occurrences missed by agreement, past or to come: neither present nor absent (ADR 0199).</summary>
    public required int OnBreak { get; init; }

    /// <summary>Occurrences cut short by cancellation, also counted under their mark or unknown.</summary>
    public required int Interrupted { get; init; }

    /// <summary>Verified minutes from complete evidence only. Null when none are known.</summary>
    public int? AttendedMinutes { get; init; }
}
