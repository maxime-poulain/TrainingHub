using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>One immutable revision on a trainer's sheet. The last revision per enrollment applies.</summary>
public sealed class OccurrenceEvaluation : ValueObject
{
    /// <summary>Time after the end of one occurrence during which the trainer can grade.</summary>
    public static readonly TimeSpan GracePeriod = TimeSpan.FromDays(7);

    /// <summary>The enrollment on this sheet.</summary>
    public EnrollmentId EnrollmentId { get; }

    /// <summary>The score for this occurrence alone.</summary>
    public EvaluationScore Score { get; }

    /// <summary>The trainer's explanation, when given.</summary>
    public string? Comment { get; }

    /// <summary>The observed conduct, independent of the grade.</summary>
    public IReadOnlyList<string> Motives { get; }

    /// <summary>When the sheet's trainer wrote this revision.</summary>
    public DateTimeOffset RecordedAt { get; }

    /// <summary>A conduct concern counts even with a high grade.</summary>
    public bool IsNegative => Score.IsNegative || Motives.Count > 0;

    private OccurrenceEvaluation(EnrollmentId enrollmentId, EvaluationScore score,
        string? comment, string[] motives, DateTimeOffset recordedAt)
    {
        EnrollmentId = enrollmentId;
        Score = score;
        Comment = comment;
        Motives = Array.AsReadOnly(motives);
        RecordedAt = recordedAt;
    }

    /// <summary>Eligibility follows the attendance mark and the outcome of that occurrence.</summary>
    public static bool Accepts(AttendanceMark mark, OccurrenceOutcome? outcome)
        => outcome?.Kind is not (OccurrenceOutcome.NotGivenName or OccurrenceOutcome.InterruptedName)
            && (mark == AttendanceMark.Present || mark == AttendanceMark.Late);

    /// <summary>Completion leaves the occurrence window intact. Cancellation ends it.</summary>
    public static bool IsOpenAt(TrainingSessionStatus status, OccurrenceSchedule schedule, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        return (status == TrainingSessionStatus.Published || status == TrainingSessionStatus.Completed)
            && schedule.StartsAt <= now && now < schedule.EndsAt + GracePeriod;
    }

    /// <summary>Check the entire revision before replacing the current assessment.</summary>
    public static Result<OccurrenceEvaluation> Create(EnrollmentId enrollmentId, EvaluationScore score,
        string? comment, IReadOnlyCollection<string> motives, DateTimeOffset recordedAt)
    {
        ArgumentNullException.ThrowIfNull(enrollmentId);
        ArgumentNullException.ThrowIfNull(score);
        return CheckFeedback(score, comment, motives).Match(
            () => Result<OccurrenceEvaluation>.Success(new OccurrenceEvaluation(enrollmentId, score,
                string.IsNullOrWhiteSpace(comment) ? null : comment.Trim(),
                [.. motives.Distinct().Order(StringComparer.Ordinal)], recordedAt)),
            Result<OccurrenceEvaluation>.Failure);
    }

    /// <summary>Conduct and its explanation can be checked even when the score was refused.</summary>
    public static Result CheckFeedback(EvaluationScore? score, string? comment, IReadOnlyCollection<string> motives)
    {
        ArgumentNullException.ThrowIfNull(motives);
        var errors = new ErrorCollection();
        if (motives.Any(motive => !ConductMotive.IsKnown(motive)))
        {
            errors.Add(AttendanceSheetErrorCodes.InvalidMotive, "Select a listed conduct reason.");
        }

        if ((score?.RequiresComment == true || motives.Contains(ConductMotive.OtherName)) && string.IsNullOrWhiteSpace(comment))
        {
            errors.Add(AttendanceSheetErrorCodes.MissingComment,
                "Explain a grade below 6 or the reason for selecting Other.");
        }

        return errors.ToResult();
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return EnrollmentId;
        yield return Score;
        yield return Comment;
        yield return RecordedAt;
        foreach (var motive in Motives)
        {
            yield return motive;
        }
    }
}
