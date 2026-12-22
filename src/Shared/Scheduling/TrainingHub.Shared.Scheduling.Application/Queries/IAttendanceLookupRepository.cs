using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>Recorded attendance for one participant or a batch of namesakes.</summary>
public interface IAttendanceLookupRepository
{
    /// <summary>Unresolved challenges to retained marks, including missing marks.</summary>
    IAsyncEnumerable<PendingReview> GetPendingReviewsAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Pending justification requests before the review deadline.</summary>
    IAsyncEnumerable<PendingAbsence> GetPendingAbsencesAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Read reviewable teaching time on a Brussels day, independently of attendance marks.</summary>
    IAsyncEnumerable<RecordedTeaching> GetTeachingAsync(DateOnly day, CancellationToken cancellationToken);

    /// <summary>Streams only the requested participants' marks, newest occurrence first.</summary>
    IAsyncEnumerable<RecordedAttendance> GetRecordedAsync(
        IReadOnlyCollection<UserId> participants, CancellationToken cancellationToken);
}

/// <summary>The columns needed to identify a mark and assess whether it can be corrected.</summary>
public sealed class RecordedAttendance
{
    /// <summary>Who held the seat.</summary>
    public required UserId Participant { get; init; }

    /// <summary>Which training's title to ask for.</summary>
    public required TrainingId TrainingId { get; init; }

    /// <summary>The marked occurrence.</summary>
    public required TrainingOccurrenceId TrainingOccurrenceId { get; init; }

    /// <summary>The seat for that occurrence.</summary>
    public required EnrollmentId EnrollmentId { get; init; }

    /// <summary>When the occurrence takes place.</summary>
    public required OccurrenceSchedule Schedule { get; init; }

    /// <summary>What became of the occurrence.</summary>
    public OccurrenceOutcome? Outcome { get; init; }

    /// <summary>The participant's time evidence.</summary>
    public IReadOnlyList<AttendanceTime> Times { get; init; } = [];

    /// <summary>Current duration when established.</summary>
    public int? AttendedMinutes { get; init; }

    /// <summary>The current mark alone.</summary>
    public required AttendanceMark Mark { get; init; }
}

/// <summary>A scheduled occurrence with a reviewable duration.</summary>
public sealed record RecordedTeaching(
    TrainingId TrainingId,
    TrainingSessionId SessionId,
    TrainingOccurrenceId OccurrenceId,
    OccurrenceSchedule Schedule,
    string Kind,
    int? TaughtMinutes);

/// <summary>One actionable request with the current occurrence schedule.</summary>
public sealed record PendingAbsence(TrainingSessionId SessionId, TrainingOccurrenceId OccurrenceId,
    OccurrenceSchedule Schedule, EnrollmentId EnrollmentId, UserId Participant, DateTimeOffset ReportedAt);

/// <summary>One request alongside the latest evidence.</summary>
public sealed record PendingReview(TrainingOccurrenceId OccurrenceId, DateTimeOffset StartsAt,
    AttendanceReview Review, AttendanceMark Current, bool CanApprove, int MarkRevision);
