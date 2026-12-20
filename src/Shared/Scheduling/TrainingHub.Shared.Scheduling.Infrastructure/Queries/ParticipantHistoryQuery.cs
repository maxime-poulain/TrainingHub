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

    /// <summary>Merge retained refusals with eligible evaluations before counting and paging.</summary>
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

        // Materialize the short refusal window first. The database can then stream the
        // attendance documents without opening a second reader on the same connection.
        var excludedSession = alert?.SessionId;
        var refusals = await RefusalsAsync(context, participant, now, excludedSession, alert?.EnrolledAt, cancellationToken)
            .ConfigureAwait(false);

        // Skip old documents in SQL. The domain checks the exact UTC anniversary below,
        // including the shorter February after a leap day.
        var cutoff = now.ToUniversalTime().AddMonths(-ParticipantRetention.EvaluationMonths);
        var candidates =
            from enrollment in context.VisibleEnrollments(now).AsNoTracking()
            where enrollment.Participant == participant && enrollment.TrainingSessionId != excludedSession
                && (enrollment.Status == EnrollmentStatus.Confirmed || enrollment.Status == EnrollmentStatus.Canceled)
            join sheet in context.AttendanceSheets.AsNoTracking() on enrollment.TrainingSessionId equals sheet.TrainingSessionId
            where sheet.Schedule.EndsAt > cutoff
            join session in context.TrainingSessions.AsNoTracking() on enrollment.TrainingSessionId equals session.Id
            orderby sheet.Schedule.StartsAt descending, sheet.TrainingOccurrenceId, enrollment.Id
            select new
            {
                EnrollmentId = enrollment.Id,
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

            // The occurrence start orders grades. At a tie, refusals come first in enrollment ID order.
            while (refusals.TryPeek(out var refusal) && refusal.RecordedAt >= row.Schedule.StartsAt)
            {
                yield return refusals.Dequeue();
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

        while (refusals.TryDequeue(out var remaining))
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

    private static async Task<Queue<ParticipantAssessment>> RefusalsAsync(
        SchedulingDbContext context, UserId participant, DateTimeOffset now, TrainingSessionId? excludedSession,
        DateTimeOffset? enrolledAt, CancellationToken cancellationToken)
    {
        var cutoff = now.ToUniversalTime().AddMonths(-ParticipantRetention.RefusalMonths);
        var candidates =
            from enrollment in context.Enrollments.AsNoTracking()
            where enrollment.Participant == participant && enrollment.Status == EnrollmentStatus.Refused
                && enrollment.TrainingSessionId != excludedSession
                && enrollment.RefusedAt > cutoff && (enrolledAt == null || enrollment.RefusedAt <= enrolledAt)
            join session in context.TrainingSessions.AsNoTracking() on enrollment.TrainingSessionId equals session.Id
            orderby enrollment.RefusedAt descending, enrollment.Id
            select new { session.TrainerId, session.TrainingId, enrollment.RefusedAt, enrollment.RefusalMotive };

        var refusals = new Queue<ParticipantAssessment>();
        await foreach (var row in candidates.AsAsyncEnumerable().WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (row.RefusalMotive is null || row.RefusedAt is not { } refusedAt
                || ParticipantRetention.RefusalExpired(refusedAt, now))
            {
                continue;
            }

            refusals.Enqueue(new ParticipantAssessment
            {
                TrainerId = row.TrainerId,
                TrainingId = row.TrainingId,
                RecordedAt = refusedAt,
                Refusal = row.RefusalMotive,
                IsProvisional = false
            });
        }

        return refusals;
    }
}
