namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>Observations for one enrollment, independent of the printable statement.</summary>
public sealed class EnrollmentParticipationSummaryHttpResponse
{
    /// <summary>Marked present.</summary>
    public required int Present { get; init; }

    /// <summary>Marked late, counted separately from present.</summary>
    public required int Late { get; init; }

    /// <summary>Marked absent on an occurrence that was not called off.</summary>
    public required int Absent { get; init; }

    /// <summary>Absences caught up on in another session. Each is counted once and stays counted as absent.</summary>
    public required int MadeUp { get; init; }

    /// <summary>Past or interrupted occurrences without a retained mark.</summary>
    public required int Unknown { get; init; }

    /// <summary>Occurrences declared not given or canceled before the start.</summary>
    public required int Undelivered { get; init; }

    /// <summary>Upcoming, ongoing or postponed occurrences without a mark.</summary>
    public required int Pending { get; init; }

    /// <summary>Missed by agreement during a break, past or to come. Counted neither present nor absent.</summary>
    public required int OnBreak { get; init; }

    /// <summary>Occurrences cut short by cancellation, also counted under their mark or unknown.</summary>
    public required int Interrupted { get; init; }

    /// <summary>Verified minutes from complete evidence only. Null when none are known.</summary>
    public int? AttendedMinutes { get; init; }
}
