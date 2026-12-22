using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>One decision view shared by the trainer roster and the administrative participant lookup.</summary>
public static class DisciplineCaseProjections
{
    /// <summary>Resolve training names in one batch for a page of a participant's sessions.</summary>
    public static async Task<PagedResult<DisciplineCaseDto>> ToDisciplineCasesAsync(
        this PagedResult<Enrollment> page, IReadOnlyList<TrainingSession> sessions, ITrainingTitleQuery titles,
        IExclusionRefundQuery exclusions, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(titles);

        ArgumentNullException.ThrowIfNull(exclusions);
        var amounts = await page.RefundsAsync(exclusions, cancellationToken);
        var sessionsById = sessions.ToDictionary(session => session.Id);
        var names = await titles.FindTitlesAsync(
            [.. sessions.Select(session => session.TrainingId.Value).Distinct()], cancellationToken);
        return page.Map(enrollment =>
        {
            var session = sessionsById[enrollment.TrainingSessionId];
            return enrollment.ToDisciplineCase(session, names.GetValueOrDefault(session.TrainingId.Value), now, amounts);
        });
    }

    internal static Task<IReadOnlyDictionary<Guid, decimal?>> RefundsAsync(
        this PagedResult<Enrollment> page, IExclusionRefundQuery exclusions, CancellationToken cancellationToken) =>
        exclusions.GetByEnrollmentIdsAsync(
            [.. page.Items.Where(item => item.ExcludedAt.HasValue).Select(item => item.Id.Value)], cancellationToken);

    internal static DisciplineCaseDto ToDisciplineCase(
        this Enrollment enrollment, TrainingSession session, string? title, DateTimeOffset now,
        IReadOnlyDictionary<Guid, decimal?> amounts)
    {
        var startsAt = session.Occurrences.Min(day => day.FirstStart);
        var endsAt = session.Occurrences.Max(day => day.Schedule.EndsAt);
        var inProgress = session.Status == TrainingSessionStatus.Published && startsAt <= now && now < endsAt;
        var reprimands = enrollment.Reprimands;
        var document = enrollment.ExclusionDocument;
        return new DisciplineCaseDto
        {
            EnrollmentId = enrollment.Id.Value,
            TrainingSessionId = session.Id.Value,
            TrainingTitle = title,
            StartsAt = startsAt,
            EndsAt = endsAt,
            InProgress = inProgress,
            ExcludedAt = enrollment.ExcludedAt,
            Motive = enrollment.ExclusionMotive?.Code,
            Explanation = enrollment.ExclusionMotive?.Explanation,
            DeliveredAt = document?.DeliveredAt,
            MeetingMode = document?.MeetingMode.Name,
            SignatureDeadline = document?.SignatureDeadline,
            SignatureMethod = document?.SignatureMethod?.Name,
            SignedAt = document?.SignedAt,
            RefusedAt = document?.RefusedAt,
            RefundDue = amounts.GetValueOrDefault(enrollment.Id.Value),
            CanPay = document?.CanPay == true,
            Reprimands = [.. reprimands.Select((item, index) => new ReprimandDto
            {
                Index = index,
                Severity = item.Severity.Name,
                Justification = item.Justification.Text,
                RecordedAt = item.RecordedAt,
                CorrectedAt = item.CorrectedAt,
                CorrectionReason = item.CorrectionReason?.Text
            })],
            ThresholdMet = Reprimand.IsThresholdMet(reprimands, now),
            MinorReprimands = [.. reprimands.Where(item => item.CorrectedAt is null && item.Severity == ReprimandSeverity.Minor).Select(item => item.RecordedAt)],
            SeriousReprimands = [.. reprimands.Where(item => item.CorrectedAt is null && item.Severity == ReprimandSeverity.Serious).Select(item => item.RecordedAt)]
        };
    }
}
