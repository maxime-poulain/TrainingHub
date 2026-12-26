using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Retention;

/// <summary>Review one chunk of attendance sheets or refused enrollments, named by their keys, in a fresh scope.</summary>
public sealed class ParticipantRetentionBatch(
    SchedulingDbContext context,
    IAttendanceSheetRepository sheets,
    IEnrollmentRepository enrollments,
    IFeedbackAnswerRepository answers,
    IRemovedAnswerRepository removedAnswers,
    IFeedbackRightRepository feedbackRights,
    ISchedulingUnitOfWork unitOfWork)
{
    /// <summary>Count retained enrollment evidence after operational access ends, including held sessions.</summary>
    public Task<int> CountRetainedEnrollmentsAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
        => context.CountExpiredEnrollmentsAsync(now, cancellationToken);

    /// <summary>
    /// Count the enrollments past their deadline that still name their participant (ADR 0184): those
    /// cleanup would unlink now, and apart from them those a hold keeps linked. Rows already unlinked
    /// are in neither total.
    /// </summary>
    public async Task<(int Due, int Held)> CountUnlinkingDueEnrollmentsAsync(
        DateTimeOffset now, IReadOnlyCollection<Guid> heldSessionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(heldSessionIds);

        // Keys only, as the unlinking step reads them. An unlinked row names its own key as participant.
        var rows = await context.UnlinkingDueEnrollments(now).AsNoTracking()
            .Select(row => new { row.Enrollment.Id, row.Enrollment.Participant, row.Enrollment.TrainingSessionId })
            .ToListAsync(cancellationToken);
        var linked = rows.Where(row => row.Participant.Value != row.Id.Value).ToList();
        var held = linked.Count(row => heldSessionIds.Contains(row.TrainingSessionId.Value));

        return (linked.Count - held, held);
    }

    /// <summary>Read only the keys whose 24 calendar months, counted from the known end, closed 31 days ago or more.</summary>
    public async Task<IReadOnlyList<EnrollmentId>> UnlinkingDueIdsAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => await context.UnlinkingDueEnrollments(now).AsNoTracking()
            .OrderBy(row => row.Enrollment.Id).Select(row => row.Enrollment.Id).ToListAsync(cancellationToken);

    /// <summary>
    /// Recheck the deadline in the writing scope. Holds and preview mode never change a row. The answer an enrollment
    /// gave to a survey forgets its author in the same save, or it would lead back to the account (ADR 0220). One the
    /// administration removed does the same, or is deleted while its warning may still count: the instant of the removal,
    /// which the warning keeps, would lead back to the account too (ADR 0225).
    /// </summary>
    public async Task UnlinkExpiredAsync(
        DateTimeOffset now, ParticipantRetentionOptions settings, IReadOnlyList<EnrollmentId> ids,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(ids);
        if (settings.ReportOnly)
        {
            return;
        }

        var page = await context.UnlinkingDueEnrollments(now).AsTracking()
            .Where(row => ids.Contains(row.Enrollment.Id)).ToListAsync(cancellationToken);
        List<EnrollmentId> unlinked = [];
        foreach (var row in page)
        {
            var enrollment = row.Enrollment;
            if (settings.HeldSessionIds.Contains(enrollment.TrainingSessionId.Value)
                || enrollment.Participant.Value == enrollment.Id.Value)
            {
                continue;
            }

            enrollment.UnlinkExpiredParticipant(row.End, now).Switch(
                () => enrollments.Update(enrollment),
                _ => throw new InvalidOperationException("The enrollment refused retention cleanup."));
            unlinked.Add(enrollment.Id);
        }

        if (unlinked.Count > 0)
        {
            foreach (var answer in await answers.GetByEnrollmentsAsync(unlinked, cancellationToken))
            {
                answer.UnlinkAuthor().Switch(
                    () => answers.Update(answer),
                    _ => throw new InvalidOperationException("The answer refused retention cleanup."));
            }

            foreach (var removed in await removedAnswers.GetByEnrollmentsAsync(unlinked, cancellationToken))
            {
                if (FeedbackRight.MayCount(removed, now))
                {
                    removedAnswers.Delete(removed);
                    continue;
                }

                removed.UnlinkAuthor().Switch(
                    () => removedAnswers.Update(removed),
                    _ => throw new InvalidOperationException("The removed answer refused retention cleanup."));
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>Count enrollments whose end is unknown, which no deadline can expire, for separate review.</summary>
    public Task<int> CountUndatedEnrollmentsAsync(CancellationToken cancellationToken = default)
        => context.CountUndatedEnrollmentsAsync(cancellationToken);

    /// <summary>The keys of every member somebody warned, read once and without their warnings.</summary>
    public async Task<IReadOnlyList<UserId>> WarnedMemberIdsAsync(CancellationToken cancellationToken = default)
        => await context.FeedbackRights.AsNoTracking()
            .OrderBy(right => right.Id)
            .Select(right => right.Id)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Erase the warnings and the suspensions that have ended, and the row of a member nothing counts against any more.
    /// </summary>
    /// <remarks>
    /// It takes no settings on purpose: these are not participant data under a retention period, so neither a hold nor the
    /// report-only mode keeps them (ADR 0225).
    /// </remarks>
    /// <returns>How many members had something to erase.</returns>
    public async Task<int> EraseEndedWarningsAsync(
        DateTimeOffset now, IReadOnlyList<UserId> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);

        var page = await context.FeedbackRights.AsTracking()
            .Where(right => ids.Contains(right.Id))
            .ToListAsync(cancellationToken);
        var due = page.Where(right => FeedbackRight.HoldsWhatEnded(right, now)).ToList();
        foreach (var right in due)
        {
            if (FeedbackRight.IsClear(right, now))
            {
                feedbackRights.Delete(right);
                continue;
            }

            right.EraseEnded(now).Switch(
                () => feedbackRights.Update(right),
                _ => throw new InvalidOperationException("The right to answer refused the cleanup."));
        }

        if (due.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return due.Count;
    }

    /// <summary>
    /// The keys of every sheet a pass reviews, read once and without their documents, so that a sheet
    /// added during the pass neither shifts a later chunk nor is reviewed twice.
    /// </summary>
    public async Task<IReadOnlyList<AttendanceSheetId>> SheetIdsAsync(CancellationToken cancellationToken = default)
        => await context.AttendanceSheets.AsNoTracking()
            .OrderBy(sheet => sheet.Id)
            .Select(sheet => sheet.Id)
            .ToListAsync(cancellationToken);

    /// <summary>The keys of every refused enrollment a pass reviews, read once and without their motives.</summary>
    public async Task<IReadOnlyList<EnrollmentId>> RefusalIdsAsync(CancellationToken cancellationToken = default)
        => await context.Enrollments.AsNoTracking()
            .Where(enrollment => enrollment.RefusedAt != null)
            .OrderBy(enrollment => enrollment.Id)
            .Select(enrollment => enrollment.Id)
            .ToListAsync(cancellationToken);

    /// <summary>Count expired documents and optionally clear them in a single optimistic commit.</summary>
    public async Task<(int Scanned, int Due, int Reminders)> ProcessAsync(
        DateTimeOffset now, ParticipantRetentionOptions settings, IReadOnlyCollection<AttendanceSheetId> ids,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(ids);

        // A rescheduled occurrence can have an interruption earlier than its current schedule.
        // Keep the candidate set independent of the columns changed by a pass.
        var page = await context.AttendanceSheets.AsTracking()
            .Where(sheet => ids.Contains(sheet.Id))
            .ToListAsync(cancellationToken);
        var available = page.Where(sheet => !settings.HeldSessionIds.Contains(sheet.TrainingSessionId.Value)).ToList();
        var due = available.Where(sheet => ParticipantRetention.NeedsCleanup(sheet, now)).ToList();
        var expiredOccurrences = available
            .Where(sheet => ParticipantRetention.AttendanceExpired(sheet.Schedule.EndsAt, sheet.Outcome, now))
            .Select(sheet => sheet.TrainingOccurrenceId).ToArray();

        var reminders = context.OccurrenceReminders.Where(row => expiredOccurrences.Contains(row.TrainingOccurrenceId));
        var reminderCount = expiredOccurrences.Length == 0 ? 0 : await reminders.CountAsync(cancellationToken);
        if (!settings.ReportOnly && (due.Count > 0 || reminderCount > 0))
        {
            foreach (var sheet in due)
            {
                sheet.RemoveExpiredData(now).Switch(
                    () => sheets.Update(sheet),
                    _ => throw new InvalidOperationException("The attendance sheet refused retention cleanup."));
            }

            if (reminderCount > 0)
            {
                context.OccurrenceReminders.RemoveRange(await reminders.ToListAsync(cancellationToken));
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return (page.Count, due.Count, reminderCount);
    }

    /// <summary>Expire confidential reasons without deleting enrollment or refund evidence.</summary>
    public async Task<(int Scanned, int Due)> ProcessRefusalsAsync(
        DateTimeOffset now, ParticipantRetentionOptions settings, IReadOnlyCollection<EnrollmentId> ids,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(ids);

        var page = await context.Enrollments.AsTracking()
            .Where(enrollment => ids.Contains(enrollment.Id) && enrollment.RefusedAt != null)
            .ToListAsync(cancellationToken);
        var due = page.Where(enrollment => enrollment.RefusalMotive is not null
            && !settings.HeldSessionIds.Contains(enrollment.TrainingSessionId.Value)
            && ParticipantRetention.RefusalExpired(enrollment.RefusedAt!.Value, now)).ToList();

        if (!settings.ReportOnly && due.Count > 0)
        {
            foreach (var enrollment in due)
            {
                enrollment.RemoveExpiredRefusalMotive(now).Switch(
                    () => enrollments.Update(enrollment),
                    _ => throw new InvalidOperationException("The enrollment refused retention cleanup."));
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return (page.Count, due.Count);
    }
}
