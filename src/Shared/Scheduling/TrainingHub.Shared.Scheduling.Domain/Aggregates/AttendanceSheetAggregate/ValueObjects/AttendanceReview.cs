using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>A participant's challenge and its administrative decision, separate from the mark.</summary>
public sealed class AttendanceReview : ValueObject
{
    /// <summary>Days from the occurrence end to challenge a mark.</summary>
    public const int RequestDays = 30;

    /// <summary>Days from the first refusal to appeal.</summary>
    public const int AppealDays = 7;

    /// <summary>The entry under review.</summary>
    public EnrollmentId EnrollmentId { get; private init; }

    /// <summary>The participant requesting review.</summary>
    public UserId Participant { get; private init; }

    /// <summary>The mark at submission, possibly missing.</summary>
    public AttendanceMark Original { get; private init; }

    /// <summary>The proposed replacement.</summary>
    public AttendanceMark Requested { get; private init; }

    /// <summary>When the request arrived.</summary>
    public DateTimeOffset RequestedAt { get; private init; }

    /// <summary>Whether this challenges an earlier refusal.</summary>
    public bool Appeal { get; private init; }

    /// <summary>The deciding administrator.</summary>
    public UserId? ReviewedBy { get; private init; }

    /// <summary>When the decision took effect.</summary>
    public DateTimeOffset? ReviewedAt { get; private init; }

    /// <summary>Null until decided.</summary>
    public bool? Accepted { get; private init; }

    private AttendanceReview(EnrollmentId enrollmentId, UserId participant, AttendanceMark original, AttendanceMark requested)
    {
        EnrollmentId = enrollmentId;
        Participant = participant;
        Original = original;
        Requested = requested;
    }

    /// <summary>Initial requests and a single appeal have separate exclusive deadlines.</summary>
    public static bool CanRequest(OccurrenceSchedule schedule, OccurrenceOutcome? outcome,
        AttendanceReview? last, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        return AttendanceMark.CanCorrectAsAdministrator(schedule, outcome, now) && now >= schedule.EndsAt
            && (last is null ? now < schedule.EndsAt.AddDays(RequestDays)
                : last is { Accepted: false, Appeal: false, ReviewedAt: { } refused }
                    && now >= refused && now < refused.AddDays(AppealDays));
    }

    /// <summary>Keep either a pending receipt or a complete, dated decision.</summary>
    public static Result<AttendanceReview> Create(EnrollmentId enrollmentId, UserId participant,
        AttendanceMark original, AttendanceMark requested, DateTimeOffset requestedAt, bool appeal,
        UserId? reviewedBy = null, DateTimeOffset? reviewedAt = null, bool? accepted = null)
    {
        ArgumentNullException.ThrowIfNull(enrollmentId);
        ArgumentNullException.ThrowIfNull(participant);
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(requested);
        if (original == requested || requested == AttendanceMark.NotRecorded
            || accepted.HasValue != (reviewedBy is not null) || accepted.HasValue != reviewedAt.HasValue
            || reviewedAt < requestedAt)
        {
            return Result<AttendanceReview>.Failure(AttendanceSheetErrorCodes.InvalidReview,
                "Request a different attendance mark and check the review details.");
        }

        return Result<AttendanceReview>.Success(new AttendanceReview(enrollmentId, participant, original, requested)
        {
            RequestedAt = requestedAt.ToUniversalTime(),
            Appeal = appeal,
            ReviewedBy = reviewedBy,
            ReviewedAt = reviewedAt?.ToUniversalTime(),
            Accepted = accepted
        });
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return EnrollmentId;
        yield return Participant;
        yield return Original;
        yield return Requested;
        yield return RequestedAt;
        yield return Appeal;
        yield return ReviewedBy;
        yield return ReviewedAt;
        yield return Accepted;
    }
}
