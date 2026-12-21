using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Participant history across trainers, without loading a session aggregate.</summary>
public static class ParticipantHistoryQuery
{
    /// <summary>Enrollment alone qualifies a member for search, regardless of attendance.</summary>
    public static async Task<IReadOnlyCollection<UserId>> FindEnrolledAsync(
        this SchedulingDbContext context, IReadOnlyCollection<UserId> participants,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(participants);
        return await context.VisibleEnrollments(now).AsNoTracking()
            .Where(enrollment => participants.Contains(enrollment.Participant))
            .Select(enrollment => enrollment.Participant)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Merge retained decisions with eligible evaluations before counting and paging.</summary>
    public static IAsyncEnumerable<ParticipantAssessment> GetAssessmentsAsync(
        this SchedulingDbContext context, UserId participant, DateTimeOffset now,
        CancellationToken cancellationToken)
        => context.GetAssessmentsAsync(participant, now, null, cancellationToken);

    internal static async IAsyncEnumerable<ParticipantAssessment> GetAssessmentsAsync(
        this SchedulingDbContext context, UserId participant, DateTimeOffset now,
        (TrainingSessionId SessionId, DateTimeOffset EnrolledAt)? alert,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(participant);

        // Materialize the short decision window first. The database can then stream the
        // attendance documents without opening a second reader on the same connection.
        var excludedSession = alert?.SessionId;
        var decisions = await DecisionsAsync(context, participant, now, excludedSession, alert?.EnrolledAt, cancellationToken)
            .ConfigureAwait(false);

        // Skip old documents in SQL. The domain checks the exact UTC anniversary below,
        // including the shorter February after a leap day.
        var cutoff = now.ToUniversalTime().AddMonths(-ParticipantRetention.EvaluationMonths);
        var candidates =
            from enrollment in context.VisibleEnrollments(now).AsNoTracking()
            where enrollment.Participant == participant && enrollment.TrainingSessionId != excludedSession
                && (enrollment.Status == EnrollmentStatus.Confirmed || enrollment.Status == EnrollmentStatus.Canceled
                    || enrollment.Status == EnrollmentStatus.Excluded || enrollment.Status == EnrollmentStatus.Left)
            join sheet in context.AttendanceSheets.AsNoTracking() on enrollment.TrainingSessionId equals sheet.TrainingSessionId
            where sheet.Schedule.EndsAt > cutoff
            join session in context.TrainingSessions.AsNoTracking() on enrollment.TrainingSessionId equals session.Id
            orderby sheet.Schedule.StartsAt descending, sheet.TrainingOccurrenceId, enrollment.Id
            select new
            {
                EnrollmentId = enrollment.Id,
                enrollment.ExcludedAt,
                session.TrainingId,
                session.Status,
                sheet.TrainerId,
                sheet.Schedule,
                sheet.Outcome,
                Entries = EF.Property<List<AttendanceEntry>>(sheet, AttendanceSheetConfiguration.EntriesField),
                Evaluations = EF.Property<List<OccurrenceEvaluation>>(sheet, AttendanceSheetConfiguration.EvaluationsField)
            };

        await foreach (var row in candidates.AsAsyncEnumerable().WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            // Both converted documents can include other participants and earlier enrollments.
            var evaluation = row.Evaluations.FindLast(item => item.EnrollmentId == row.EnrollmentId);
            var entry = row.Entries.Find(item => item.EnrollmentId == row.EnrollmentId);
            if (evaluation is null || entry is null || !OccurrenceEvaluation.Accepts(entry.Mark, row.Outcome)
                || ParticipantRetention.EvaluationExpired(row.Schedule.EndsAt, row.Outcome, now))
            {
                continue;
            }

            // For an alert, count a negative assessment for the sitting in which the exclusion
            // took effect only once. The trainer's history still shows both entries.
            if (alert is { } request && row.ExcludedAt is { } excluded && excluded <= request.EnrolledAt
                && row.Schedule.StartsAt <= excluded && excluded < row.Schedule.EndsAt
                && excluded.ToUniversalTime().AddMonths(ParticipantRetention.ExclusionMonths) > now)
            {
                continue;
            }

            // The occurrence start orders grades. At a tie, decisions come first in enrollment ID order.
            while (decisions.TryPeek(out var refusal) && refusal.RecordedAt >= row.Schedule.StartsAt)
            {
                yield return decisions.Dequeue();
            }

            yield return new ParticipantAssessment
            {
                TrainerId = row.TrainerId,
                TrainingId = row.TrainingId,
                Evaluation = evaluation,
                EvaluationAtEnrollment = alert is { } seat
                    ? EvaluationAt(entry, row.Evaluations, row.Outcome, seat.EnrolledAt)
                    : null,
                RecordedAt = evaluation.RecordedAt,
                IsProvisional = OccurrenceEvaluation.IsOpenAt(row.Status, row.Schedule, now)
            };
        }

        while (decisions.TryDequeue(out var remaining))
        {
            yield return remaining;
        }
    }

    private static OccurrenceEvaluation? EvaluationAt(
        AttendanceEntry entry, List<OccurrenceEvaluation> revisions, OccurrenceOutcome? outcome, DateTimeOffset enrolledAt)
    {
        // The first subsequent correction tells us which mark was in force at enrollment.
        var mark = entry.Corrections.FirstOrDefault(change => change.CorrectedAt > enrolledAt)?.PreviousMark ?? entry.Mark;
        return OccurrenceEvaluation.Accepts(mark, outcome)
            ? revisions.FindLast(item => item.EnrollmentId == entry.EnrollmentId && item.RecordedAt <= enrolledAt)
            : null;
    }

    private static async Task<Queue<ParticipantAssessment>> DecisionsAsync(
        SchedulingDbContext context, UserId participant, DateTimeOffset now, TrainingSessionId? excludedSession,
        DateTimeOffset? enrolledAt, CancellationToken cancellationToken)
    {
        var refusalCutoff = now.ToUniversalTime().AddMonths(-ParticipantRetention.RefusalMonths);
        var exclusionCutoff = now.ToUniversalTime().AddMonths(-ParticipantRetention.ExclusionMonths);
        var candidates =
            from enrollment in context.Enrollments.AsNoTracking()
            where enrollment.Participant == participant && enrollment.TrainingSessionId != excludedSession
                && ((enrollment.Status == EnrollmentStatus.Refused && enrollment.RefusedAt > refusalCutoff
                        && (enrolledAt == null || enrollment.RefusedAt <= enrolledAt))
                    || (enrollment.Status == EnrollmentStatus.Excluded && enrollment.ExcludedAt > exclusionCutoff
                        && (enrolledAt == null || enrollment.ExcludedAt <= enrolledAt)))
            join session in context.TrainingSessions.AsNoTracking() on enrollment.TrainingSessionId equals session.Id
            orderby enrollment.ExcludedAt ?? enrollment.RefusedAt descending, enrollment.Id
            select new { session.TrainerId, session.TrainingId, enrollment.RefusedAt, enrollment.RefusalMotive, enrollment.ExcludedAt };

        var decisions = new Queue<ParticipantAssessment>();
        await foreach (var row in candidates.AsAsyncEnumerable().WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (row.ExcludedAt is { } excludedAt && excludedAt <= now
                && excludedAt.ToUniversalTime().AddMonths(ParticipantRetention.ExclusionMonths) > now)
            {
                decisions.Enqueue(new ParticipantAssessment
                {
                    TrainerId = row.TrainerId,
                    TrainingId = row.TrainingId,
                    RecordedAt = excludedAt,
                    IsExclusion = true,
                    IsProvisional = false
                });
            }
            else if (row.RefusalMotive is not null && row.RefusedAt is { } refusedAt
                && !ParticipantRetention.RefusalExpired(refusedAt, now))
            {
                decisions.Enqueue(new ParticipantAssessment
                {
                    TrainerId = row.TrainerId,
                    TrainingId = row.TrainingId,
                    RecordedAt = refusedAt,
                    Refusal = row.RefusalMotive,
                    IsProvisional = false
                });
            }
        }

        return decisions;
    }
}
