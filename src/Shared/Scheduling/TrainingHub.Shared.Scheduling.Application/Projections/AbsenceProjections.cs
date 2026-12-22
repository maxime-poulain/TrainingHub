using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>Read advance reports independently of whether the attendance sheet has opened.</summary>
public static class AbsenceProjections
{
    /// <summary>Only the currently assigned trainer can read these reports.</summary>
    public static TrainingOccurrence? AssignedDay(TrainingSession? session, TrainingOccurrenceId occurrenceId, TrainerId trainer)
        => session is not null && (session.Status == TrainingSessionStatus.Published || session.Status == TrainingSessionStatus.Completed)
            ? session.Occurrences.SingleOrDefault(day => day.Id == occurrenceId && !day.AwaitsNewDate && !day.NeedsReplacement
                && (day.ReplacementTrainerId ?? session.TrainerId) == trainer)
            : null;

    /// <summary>Look up names in a single batch, only for participants who declared an absence.</summary>
    public static async Task<PagedResult<AbsenceReportDto>> ReportsAsync(
        TrainingSessionId sessionId, TrainingOccurrence day, IReadOnlyList<Enrollment> confirmed, IAccountNameStore accounts,
        DateTimeOffset now, PageRequest paging, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paging);
        ArgumentNullException.ThrowIfNull(sessionId);
        ArgumentNullException.ThrowIfNull(day);
        ArgumentNullException.ThrowIfNull(confirmed);
        ArgumentNullException.ThrowIfNull(accounts);
        if (ParticipantRetention.AttendanceExpired(day.Schedule.EndsAt, null, now))
        {
            return new PagedResult<AbsenceReportDto>([], paging.Page, paging.PageSize, 0);
        }

        var reports = from enrollment in confirmed
                      from report in enrollment.AbsenceReports
                      where report.TrainingOccurrenceId == day.Id
                      orderby report.ReportedAt, enrollment.Id.Value
                      select (enrollment, report);
        var page = new StreamingPage<(Enrollment enrollment, AbsenceReport report)>(paging);
        foreach (var item in reports)
        {
            page.Include(item);
        }

        var result = page.ToPagedResult();
        var names = await accounts.FindManyAsync([.. result.Items.Select(item => item.enrollment.Participant.Value)], cancellationToken);
        return result.Map(item =>
        {
            var name = names.GetValueOrDefault(item.enrollment.Participant.Value);
            return new AbsenceReportDto(
                TrainingSessionId: sessionId.Value,
                TrainingOccurrenceId: day.Id.Value,
                StartsAt: day.Schedule.StartsAt,
                EndsAt: day.Schedule.EndsAt,
                EnrollmentId: item.enrollment.Id.Value,
                Firstname: name?.Firstname,
                Lastname: name?.Lastname,
                AbsenceStatus: "Reported",
                ReportedAt: item.report.ReportedAt,
                CanReview: false);
        });
    }

    /// <summary>Resolve names only for the page of pending requests the administration sees.</summary>
    public static async Task<PagedResult<AbsenceReportDto>> PendingAsync(
        this IAsyncEnumerable<PendingAbsence> reports, PageRequest paging, IAccountNameStore accounts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reports);
        ArgumentNullException.ThrowIfNull(accounts);
        var page = new StreamingPage<PendingAbsence>(paging);
        await foreach (var report in reports.WithCancellation(cancellationToken))
        {
            page.Include(report);
        }

        var result = page.ToPagedResult();
        var names = await accounts.FindManyAsync([.. result.Items.Select(item => item.Participant.Value).Distinct()], cancellationToken);
        return result.Map(item =>
        {
            var name = names.GetValueOrDefault(item.Participant.Value);
            return new AbsenceReportDto(
                TrainingSessionId: item.SessionId.Value,
                TrainingOccurrenceId: item.OccurrenceId.Value,
                StartsAt: item.Schedule.StartsAt,
                EndsAt: item.Schedule.EndsAt,
                EnrollmentId: item.EnrollmentId.Value,
                Firstname: name?.Firstname,
                Lastname: name?.Lastname,
                AbsenceStatus: "Pending",
                ReportedAt: item.ReportedAt,
                CanReview: true);
        });
    }
}
