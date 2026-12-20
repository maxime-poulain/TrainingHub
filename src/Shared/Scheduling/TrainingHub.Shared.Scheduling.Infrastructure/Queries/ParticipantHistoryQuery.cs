using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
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

    /// <summary>Read the current revision for each eligible seat before counting and paging.</summary>
    public static async IAsyncEnumerable<ParticipantAssessment> GetAssessmentsAsync(
        this SchedulingDbContext context, UserId participant, DateTimeOffset now,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(participant);

        // Skip old documents in SQL. The domain checks the exact UTC anniversary below,
        // including the shorter February after a leap day.
        var cutoff = now.ToUniversalTime().AddMonths(-ParticipantRetention.EvaluationMonths);
        var candidates =
            from enrollment in context.VisibleEnrollments(now).AsNoTracking()
            where enrollment.Participant == participant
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

            yield return new ParticipantAssessment
            {
                TrainerId = row.TrainerId,
                TrainingId = row.TrainingId,
                Evaluation = evaluation,
                IsProvisional = OccurrenceEvaluation.IsOpenAt(row.Status, row.Schedule, now)
            };
        }
    }
}
