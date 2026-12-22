using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Queries;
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
            .Where(day => day.DeclinedAt is null)
            .Where(day => enrollment.LeftAt is null || (!day.Postponed && (day.InterruptedStart ?? day.StartsAt) <= enrollment.LeftAt))
            .Where(day => enrollment.ExcludedAt is null || (day.InterruptedStart ?? day.StartsAt) <= enrollment.ExcludedAt)
            .Select(day => (Day: day, Sheet: byOccurrence.GetValueOrDefault(day.Id)))
            .ToArray();
        var counts = days.CountBy(item => Classify(enrollment, item.Day, item.Sheet, now))
            .ToDictionary();
        var verified = days
            .Where(item => item.Sheet?.Outcome?.Kind == OccurrenceOutcome.GivenName
                           && Classify(enrollment, item.Day, item.Sheet, now) is Category.Present or Category.Late)
            .Select(item => item.Sheet!)
            .Select(sheet => sheet.Entries.First(entry => entry.EnrollmentId.Value == enrollment.Id)
                .AttendedMinutes(sheet.Schedule, sheet.Outcome))
            .OfType<int>().ToArray();
        var summary = new ParticipationSummaryDto
        {
            AttendedMinutes = verified.Length == 0 ? null : verified.Sum(),
            Present = counts.GetValueOrDefault(Category.Present),
            Late = counts.GetValueOrDefault(Category.Late),
            Absent = counts.GetValueOrDefault(Category.Absent),
            Unknown = counts.GetValueOrDefault(Category.Unknown),
            OnBreak = counts.GetValueOrDefault(Category.OnBreak),
            Undelivered = counts.GetValueOrDefault(Category.Undelivered),
            Pending = counts.GetValueOrDefault(Category.Pending),
            Interrupted = days.Count(item => !item.Day.OnBreak && item.Sheet?.Outcome?.Kind == OccurrenceOutcome.InterruptedName)
        };
        var reviews = days.Select(item => Receipt(enrollment.Id, item.Sheet, now))
            .OfType<AttendanceReceiptDto>().ToList();
        return enrollment with { Participation = summary, AttendanceReviews = reviews };
    }

    private static AttendanceReceiptDto? Receipt(Guid enrollmentId, AttendanceSheet? sheet, DateTimeOffset now)
    {
        if (sheet is null || ParticipantRetention.AttendanceExpired(sheet.Schedule.EndsAt, sheet.Outcome, now)
            || sheet.Entries.FirstOrDefault(entry => entry.EnrollmentId.Value == enrollmentId) is not { } entry)
        {
            return null;
        }

        var last = sheet.Reviews.LastOrDefault(review => review.EnrollmentId == entry.EnrollmentId);
        var canRequest = AttendanceReview.CanRequest(sheet.Schedule, sheet.Outcome, last, now);
        return !canRequest && last is null ? null : new AttendanceReceiptDto(sheet.TrainingOccurrenceId.Value,
            sheet.Schedule.StartsAt, entry.Mark.Name, last?.Requested.Name, last?.RequestedAt, last?.ReviewedAt,
            last?.Accepted, last?.Appeal ?? false, canRequest);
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

        // Missed by agreement: no mark was taken, and an unrecorded one would read as doubt (ADR 0199).
        if (day.OnBreak)
        {
            return Category.OnBreak;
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

    private enum Category { Present, Late, Absent, Unknown, Undelivered, Pending, OnBreak }

    /// <summary>Resolve names for the requested page only.</summary>
    public static async Task<PagedResult<PendingReviewDto>> PendingReviewsAsync(
        this IAsyncEnumerable<PendingReview> requests, PageRequest paging, IAccountNameStore accounts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(accounts);
        var page = new StreamingPage<PendingReview>(paging);
        await foreach (var request in requests.WithCancellation(cancellationToken))
        {
            page.Include(request);
        }

        var result = page.ToPagedResult();
        var names = await accounts.FindManyAsync([.. result.Items.Select(item => item.Review.Participant.Value).Distinct()], cancellationToken);
        return result.Map(item =>
        {
            var review = item.Review;
            var name = names.GetValueOrDefault(review.Participant.Value);
            return new PendingReviewDto(item.OccurrenceId.Value, item.StartsAt, review.EnrollmentId.Value,
                name?.Firstname, name?.Lastname, review.Original.Name, item.Current.Name, review.Requested.Name,
                review.RequestedAt, review.Appeal, item.CanApprove, item.MarkRevision);
        });
    }
}
