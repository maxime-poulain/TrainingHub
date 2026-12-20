using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>Read each attendee once per eligible occurrence and count only the latest grade for that occurrence.</summary>
public static class EvaluationProjections
{
    /// <summary>Build a session register at one instant, resolving names in one batch.</summary>
    public static async Task<SessionEvaluationsDto> ToEvaluationsAsync(
        this IReadOnlyCollection<AttendanceSheet> sheets,
        IReadOnlyCollection<Enrollment> enrollments,
        TrainingSessionStatus status,
        IAccountNameStore accounts,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(enrollments);
        ArgumentNullException.ThrowIfNull(accounts);

        var participants = enrollments.ToDictionary(item => item.Id, item => item.Participant.Value);
        var retained = sheets.Where(sheet => !ParticipantRetention.AttendanceExpired(sheet.Schedule.EndsAt, sheet.Outcome, now));
        var rows = retained.OrderBy(sheet => sheet.Schedule.StartsAt).SelectMany(sheet =>
        {
            IReadOnlyList<OccurrenceEvaluation> revisions = ParticipantRetention.EvaluationExpired(
                sheet.Schedule.EndsAt, sheet.Outcome, now) ? [] : sheet.Evaluations;
            var latest = revisions.GroupBy(item => item.EnrollmentId)
                .ToDictionary(group => group.Key, group => group.Last());
            return sheet.Entries.Where(entry => OccurrenceEvaluation.Accepts(entry.Mark, sheet.Outcome)
                    && participants.ContainsKey(entry.EnrollmentId))
                .Select(entry => new { Sheet = sheet, entry.EnrollmentId, Grade = latest.GetValueOrDefault(entry.EnrollmentId) });
        }).ToList();
        var names = await accounts.FindManyAsync(
            [.. rows.Select(row => participants[row.EnrollmentId]).Distinct()], cancellationToken);
        var grades = rows.Where(row => row.Grade is not null)
            .ToLookup(row => row.EnrollmentId, row => (decimal)row.Grade!.Score.Value);
        var averages = grades.ToDictionary(group => group.Key,
            group => (Mean: Math.Round(group.Average(), 2, MidpointRounding.AwayFromZero), Count: group.Count()));

        return new SessionEvaluationsDto
        {
            Entries =
            [
                .. rows.Select(row =>
                {
                    var name = names.GetValueOrDefault(participants[row.EnrollmentId]);
                    var (mean, count) = averages.GetValueOrDefault(row.EnrollmentId);
                    return new ParticipantEvaluationDto(
                        row.Sheet.TrainingOccurrenceId.Value,
                        row.Sheet.Schedule.StartsAt,
                        row.Sheet.EvaluationDeadline,
                        row.EnrollmentId.Value,
                        name?.Firstname,
                        name?.Lastname)
                    {
                        CanEvaluate = OccurrenceEvaluation.IsOpenAt(status, row.Sheet.Schedule, now),
                        Score = row.Grade?.Score.Value,
                        Comment = row.Grade?.Comment,
                        Motives = row.Grade?.Motives ?? [],
                        IsNegative = row.Grade?.IsNegative ?? false,
                        Average = count == 0 ? null : mean,
                        GradeCount = count
                    };
                })
            ]
        };
    }
}
