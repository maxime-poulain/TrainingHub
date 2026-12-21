using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>On the participant's detail, count each occurrence once, including those without a sheet.</summary>
public static class ParticipationProjections
{
    /// <summary>Avoid reading the roster when no occurrence could have started.</summary>
    public static bool NeedsAttendanceSheets(this EnrollmentDto enrollment, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        return EligibleSession(enrollment) is { } session
               && session.Occurrences.Any(day => (day.InterruptedStart ?? day.StartsAt) <= now);
    }

    /// <summary>Use the current mark of this enrollment only. Delivery alone establishes no participation.</summary>
    public static EnrollmentDto WithParticipation(this EnrollmentDto enrollment, IReadOnlyCollection<AttendanceSheet> sheets,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(sheets);
        if (EligibleSession(enrollment) is not { } session)
        {
            return enrollment;
        }

        var byOccurrence = sheets.Where(sheet => sheet.TrainingSessionId.Value == enrollment.TrainingSessionId)
            .ToDictionary(sheet => sheet.TrainingOccurrenceId.Value);
        var days = session.Occurrences
            .Where(day => enrollment.LeftAt is null || (!day.Postponed && (day.InterruptedStart ?? day.StartsAt) <= enrollment.LeftAt))
            .Where(day => enrollment.ExcludedAt is null || (day.InterruptedStart ?? day.StartsAt) <= enrollment.ExcludedAt)
            .Select(day => (Day: day, Sheet: byOccurrence.GetValueOrDefault(day.Id)))
            .ToArray();
        var counts = days.CountBy(item => Classify(enrollment, item.Day, item.Sheet, now))
            .ToDictionary();
        var summary = new ParticipationSummaryDto
        {
            Present = counts.GetValueOrDefault(Category.Present),
            Late = counts.GetValueOrDefault(Category.Late),
            Absent = counts.GetValueOrDefault(Category.Absent),
            Unknown = counts.GetValueOrDefault(Category.Unknown),
            Undelivered = counts.GetValueOrDefault(Category.Undelivered),
            Pending = counts.GetValueOrDefault(Category.Pending),
            Interrupted = days.Count(item => item.Sheet?.Outcome?.Kind == OccurrenceOutcome.InterruptedName)
        };
        return enrollment with { Participation = summary };
    }

    private static EnrollmentSessionDto? EligibleSession(EnrollmentDto enrollment) =>
        enrollment.Status is "Confirmed" or "Canceled" or "Excluded" or "Left" ? enrollment.Session : null;

    private static Category Classify(EnrollmentDto enrollment, EnrollmentOccurrenceDto day, AttendanceSheet? sheet,
        DateTimeOffset now)
    {
        var outcome = sheet?.Outcome;
        if (outcome?.Kind == OccurrenceOutcome.NotGivenName
            || (enrollment.CanceledAt is { } canceledAt && (day.InterruptedStart ?? day.StartsAt) > canceledAt)
            || (enrollment.CanceledAt.HasValue && day.Postponed && !day.InterruptedStart.HasValue))
        {
            return Category.Undelivered;
        }

        var mark = sheet is null || ParticipantRetention.AttendanceExpired(sheet.Schedule.EndsAt, outcome, now)
            ? null
            : sheet.Entries.FirstOrDefault(entry => entry.EnrollmentId.Value == enrollment.Id)?.Mark;
        if (mark == AttendanceMark.Present)
        {
            return Category.Present;
        }

        if (mark == AttendanceMark.Late)
        {
            return Category.Late;
        }

        if (mark == AttendanceMark.Absent)
        {
            return Category.Absent;
        }

        return outcome is null && !enrollment.CanceledAt.HasValue && (day.Postponed || day.EndsAt > now)
            ? Category.Pending
            : Category.Unknown;
    }

    private enum Category { Present, Late, Absent, Unknown, Undelivered, Pending }
}
