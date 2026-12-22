using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// Valid evaluations, observations and teaching times, as the application layer hands them to a sheet.
/// </summary>
public static class Evaluations
{
    /// <summary>An evaluation the domain accepts.</summary>
    public static OccurrenceEvaluation Of(EnrollmentId enrollmentId, int score, string? comment,
        IReadOnlyCollection<string> motives, DateTimeOffset recordedAt)
        => OccurrenceEvaluation.Create(enrollmentId, Score(score), comment, motives, recordedAt).ShouldBeSuccess();

    /// <summary>A grade from 0 to 10.</summary>
    public static EvaluationScore Score(int value) => EvaluationScore.Create(value).ShouldBeSuccess();

    /// <summary>A private observation, written at the given instant.</summary>
    public static AttendanceObservation Observation(string text, DateTimeOffset recordedAt)
        => AttendanceObservation.Create(text, recordedAt).ShouldBeSuccess();

    /// <summary>A teaching time.</summary>
    public static TaughtMinutes Minutes(int value) => TaughtMinutes.Create(value).ShouldBeSuccess();
}
