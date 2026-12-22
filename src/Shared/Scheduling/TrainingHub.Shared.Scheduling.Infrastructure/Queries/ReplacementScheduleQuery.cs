using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Only the invited trainer sees the answer controls. No reason for absence is read.</summary>
public sealed class ReplacementScheduleQuery(
    SchedulingDbContext context, ICurrentUserService caller, ITrainingTitleQuery titles, TimeProvider clock)
    : IReplacementScheduleQuery
{
    /// <inheritdoc />
    public async Task<PagedResult<ReplacementSessionDto>> GetAsync(bool administration, PageRequest paging, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var trainer = administration ? null : TrainerId.Create(caller.TrainerId);
        var sessions = context.TrainingSessions.AsNoTracking().AsSplitQuery()
            .Where(item => item.Status == TrainingSessionStatus.Published
                || (trainer != null && (item.Status == TrainingSessionStatus.Completed || item.Status == TrainingSessionStatus.Canceled)
                    && item.Occurrences.Any(slot => slot.ReplacementTrainerId == trainer && slot.Schedule.StartsAt <= now)));
        if (trainer is not null)
        {
            sessions = sessions.Where(item => item.TrainerId == trainer
                || item.Occurrences.Any(slot => slot.ReplacementTrainerId == trainer)
                || item.Replacements.Any(invitation => invitation.CandidateId == trainer
                    && invitation.Outcome == TrainerReplacement.Pending && invitation.ExpiresAt > now));
        }

        var page = await sessions.OrderByDescending(item => item.Replacements.Any(invitation =>
                invitation.Outcome == TrainerReplacement.Pending && invitation.ExpiresAt > now))
            .ThenByDescending(item => item.Occurrences.Any(slot => slot.NeedsReplacement || slot.Schedule.StartsAt > now))
            // Among them, the sessions with an occurrence awaiting a new date, the longest wait first:
            // nothing else brings an old postponement back in front of its organizer (ADR 0186).
            .ThenByDescending(item => item.Occurrences.Any(slot => slot.PostponedAt != null))
            .ThenBy(item => item.Occurrences.Min(slot => slot.PostponedAt))
            .ThenBy(item => item.Id).ToPagedResultAsync(paging, cancellationToken);
        var names = await titles.FindTitlesAsync([.. page.Items.Select(item => item.TrainingId.Value).Distinct()], cancellationToken);
        return page.Map(session =>
        {
            var slots = new List<ReplacementSlotDto>();
            foreach (var item in session.Occurrences.OrderBy(slot => slot.Schedule.StartsAt))
            {
                var assigned = item.ReplacementTrainerId ?? session.TrainerId;
                var invitation = session.Replacements.FirstOrDefault(proposal => proposal.Selection.Contains(item.Id)
                    && proposal.Outcome == TrainerReplacement.Pending && proposal.ExpiresAt > now);
                if (trainer is not null && trainer != assigned && invitation?.CandidateId != trainer && trainer != session.TrainerId)
                {
                    continue;
                }

                slots.Add(new ReplacementSlotDto(item.Id.Value, assigned.Value, item.Schedule.StartsAt, item.Schedule.EndsAt,
                    item.NeedsReplacement, item.AwaitsNewDate, item.PostponedAt,
                    session.Status == TrainingSessionStatus.Published && invitation is null && (administration || session.TrainerId == trainer) && (item.FirstStart > now || item.NeedsReplacement),
                    session.Status == TrainingSessionStatus.Published && (administration || session.TrainerId == trainer)
                        && item.PostponedAt is null && item.FirstStart > now,
                    assigned == trainer && !item.NeedsReplacement && !item.AwaitsNewDate
                        && session.Status != TrainingSessionStatus.Canceled,
                    assigned == trainer && !item.NeedsReplacement && item.FirstStart <= now,
                    trainer is not null && invitation?.CandidateId == trainer ? invitation.Id.Value : null,
                    invitation?.CandidateId.Value, invitation?.ProposedSchedule?.StartsAt, invitation?.ProposedSchedule?.EndsAt,
                    invitation?.ExpiresAt));
            }

            return new ReplacementSessionDto(session.Id.Value, names.GetValueOrDefault(session.TrainingId.Value), slots,
                trainer is not null && DisciplineAuthority.CanAct(session, trainer, now));
        });
    }
}
