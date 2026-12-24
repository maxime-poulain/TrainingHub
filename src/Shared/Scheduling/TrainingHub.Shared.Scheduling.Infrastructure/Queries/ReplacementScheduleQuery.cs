using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Only the trainer asked sees the answer controls. No reason for absence is read.</summary>
public sealed class ReplacementScheduleQuery(
    SchedulingDbContext context, ICurrentUserService caller, ITrainingTitleQuery titles, TimeProvider clock,
    IAccountNameStore accounts)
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
                // An invitation concerns nobody while a colleague holds every class (ADR 0214).
                || (item.Occurrences.Any(slot => slot.NeedsReplacement && slot.ReplacementTrainerId == null)
                    && item.Replacements.Any(invitation => invitation.CandidateId == trainer
                        && invitation.Outcome == TrainerReplacement.Pending && invitation.ExpiresAt > now)));
        }

        var page = await sessions.OrderByDescending(item => item.Replacements.Any(invitation =>
                (invitation.Outcome == TrainerReplacement.Pending || invitation.Outcome == TrainerReplacement.ReturnRequested)
                && invitation.ExpiresAt > now))
            .ThenByDescending(item => item.Occurrences.Any(slot => slot.NeedsReplacement || slot.Schedule.StartsAt > now))
            // Among them, the sessions with an occurrence awaiting a new date, the longest wait first:
            // nothing else brings an old postponement back in front of its organizer (ADR 0186).
            .ThenByDescending(item => item.Occurrences.Any(slot => slot.PostponedAt != null))
            .ThenBy(item => item.Occurrences.Min(slot => slot.PostponedAt))
            .ThenBy(item => item.Id).ToPagedResultAsync(paging, cancellationToken);
        var names = await titles.FindTitlesAsync([.. page.Items.Select(item => item.TrainingId.Value).Distinct()], cancellationToken);
        var authors = page.Items.Where(session => administration || session.TrainerId == trainer)
            .SelectMany(session => session.Occurrences).SelectMany(item => item.VenueChanges)
            .Select(change => change.ChangedBy.Value).Distinct().ToList();
        var people = authors.Count == 0
            ? new Dictionary<Guid, AccountHolderName>()
            : await accounts.FindManyAsync(authors, cancellationToken);

        var published = page.Items.Where(session => session.Status == TrainingSessionStatus.Published)
            .Select(session => session.Id).ToList();
        var accommodated = published.Count == 0
            ? []
            : await context.Enrollments.AsNoTracking()
                .Where(enrollment => published.Contains(enrollment.TrainingSessionId)
                    && enrollment.Status == EnrollmentStatus.Confirmed && enrollment.AccommodationRequest != null)
                .ToListAsync(cancellationToken);

        return page.Map(session =>
        {
            var asking = accommodated.Where(enrollment => enrollment.TrainingSessionId == session.Id).ToList();
            var organizes = administration || session.TrainerId == trainer;
            var slots = new List<ReplacementSlotDto>();
            foreach (var item in session.Occurrences.OrderBy(slot => slot.Schedule.StartsAt))
            {
                var assigned = item.ReplacementTrainerId ?? session.TrainerId;
                var invitation = session.Replacements.FirstOrDefault(proposal => proposal.Selection.Contains(item.Id)
                    && proposal.Outcome is TrainerReplacement.Pending or TrainerReplacement.ReturnRequested && proposal.ExpiresAt > now
                    && ReplacementConsent.AnsweredBy(session, proposal) is not null);
                var answering = invitation is null ? null : ReplacementConsent.AnsweredBy(session, invitation);
                if (trainer is not null && trainer != assigned && answering != trainer && trainer != session.TrainerId)
                {
                    continue;
                }

                var (requests, toCheck) = organizes || assigned == trainer
                    ? AccommodationProjections.CountFor(item, asking, now)
                    : default;
                slots.Add(new ReplacementSlotDto(item.Id.Value, assigned.Value, item.Schedule.StartsAt, item.Schedule.EndsAt,
                    item.NeedsReplacement, item.AwaitsNewDate, item.PostponedAt,
                    session.Status == TrainingSessionStatus.Published && invitation is null && organizes
                        && item.ReplacementTrainerId is null && (item.FirstStart > now || item.NeedsReplacement),
                    session.Status == TrainingSessionStatus.Published && organizes
                        && item.PostponedAt is null && item.FirstStart > now,
                    session.Status == TrainingSessionStatus.Published && organizes && session.Occurrences.Count > 1
                        && item.InterruptedStart is null && (item.AwaitsNewDate || item.FirstStart > now),
                    session.Status == TrainingSessionStatus.Published && organizes && session.Delivery?.Location is not null
                        && !item.AwaitsNewDate && item.FirstStart > now,
                    assigned == trainer && !item.NeedsReplacement && !item.AwaitsNewDate
                        && session.Status != TrainingSessionStatus.Canceled,
                    assigned == trainer && !item.NeedsReplacement && item.FirstStart <= now,
                    trainer is not null && answering == trainer ? invitation?.Id.Value : null,
                    answering?.Value, invitation?.ProposedSchedule?.StartsAt, invitation?.ProposedSchedule?.EndsAt,
                    invitation?.ExpiresAt)
                {
                    AskedBack = invitation?.Outcome == TrainerReplacement.ReturnRequested,
                    CanTakeBack = session.Status == TrainingSessionStatus.Published && organizes && item.NeedsReplacement
                        && item.ReplacementTrainerId is null && !item.AwaitsNewDate && item.FirstStart > now,
                    CanRequestReturn = session.Status == TrainingSessionStatus.Published && trainer == session.TrainerId
                        && item.ReplacementTrainerId is not null && invitation is null && item.FirstStart > now,
                    HeldByAColleague = organizes && item.ReplacementTrainerId is not null,
                    CanGiveUp = session.Status == TrainingSessionStatus.Published && trainer is not null
                        && item.ReplacementTrainerId == trainer && item.FirstStart > now,
                    Venue = organizes || assigned == trainer ? session.Delivery?.At(item.ReplacementVenue).ToVenueDto() : null,
                    OnsiteSeatsTaken = organizes || assigned == trainer ? item.Occupancy.Onsite : 0,
                    AccommodationRequests = requests,
                    AccommodationsToCheck = toCheck,
                    VenueChanges = organizes
                        ? item.VenueChanges.ToDtos(author => people.GetValueOrDefault(author) is { } name ? $"{name.Firstname} {name.Lastname}" : null)
                        : []
                });
            }

            return new ReplacementSessionDto(session.Id.Value, names.GetValueOrDefault(session.TrainingId.Value), slots,
                organizes ? session.CanceledOccurrences.ToDtos() : [],
                trainer is not null && DisciplineAuthority.CanAct(session, trainer, now));
        });
    }
}
