using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>A participant's advance declaration, independent of the trainer's attendance mark.</summary>
public sealed class AbsenceReport : ValueObject
{
    /// <summary>The day, unchanged by moving the appointment.</summary>
    public TrainingOccurrenceId TrainingOccurrenceId { get; }

    /// <summary>When the participant reported the absence.</summary>
    public DateTimeOffset ReportedAt { get; }

    /// <summary>Whether the participant also asked for justification.</summary>
    public bool JustificationRequested { get; }

    /// <summary>The administrator who decided the request.</summary>
    public UserId? ReviewedBy { get; }

    /// <summary>When the decision was made.</summary>
    public DateTimeOffset? ReviewedAt { get; }

    /// <summary>The decision, absent until a requested justification is reviewed.</summary>
    public bool? Accepted { get; }

    /// <summary>The declaration and justification state, never evidence of attendance.</summary>
    public string Status => Accepted switch
    {
        true => "Accepted",
        false => "Rejected",
        null => JustificationRequested ? "Pending" : "Reported"
    };

    private AbsenceReport(TrainingOccurrenceId occurrenceId, DateTimeOffset reportedAt, bool justificationRequested,
        UserId? reviewedBy, DateTimeOffset? reviewedAt, bool? accepted)
    {
        TrainingOccurrenceId = occurrenceId;
        ReportedAt = reportedAt.ToUniversalTime();
        JustificationRequested = justificationRequested;
        ReviewedBy = reviewedBy;
        ReviewedAt = reviewedAt?.ToUniversalTime();
        Accepted = accepted;
    }

    /// <summary>Build a report with either a complete review or no decision at all.</summary>
    public static Result<AbsenceReport> Create(TrainingOccurrenceId occurrenceId, DateTimeOffset reportedAt,
        bool justificationRequested, UserId? reviewedBy = null, DateTimeOffset? reviewedAt = null, bool? accepted = null)
    {
        ArgumentNullException.ThrowIfNull(occurrenceId);
        if ((reviewedBy is not null) != accepted.HasValue || reviewedAt.HasValue != accepted.HasValue
            || reviewedAt < reportedAt || (accepted.HasValue && !justificationRequested))
        {
            return Result<AbsenceReport>.Failure(EnrollmentErrorCodes.InvalidAbsence, "This absence review is not valid.");
        }

        return Result<AbsenceReport>.Success(
            new AbsenceReport(occurrenceId, reportedAt, justificationRequested, reviewedBy, reviewedAt, accepted));
    }

    /// <summary>Administration can review until the attendance recording deadline, including before teaching.</summary>
    public bool CanReview(DateTimeOffset endsAt, DateTimeOffset now)
        => JustificationRequested && !Accepted.HasValue && now >= ReportedAt && now < endsAt + AttendanceMark.RecordingPeriod;

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return TrainingOccurrenceId;
        yield return ReportedAt;
        yield return JustificationRequested;
        yield return ReviewedBy;
        yield return ReviewedAt;
        yield return Accepted;
    }
}
