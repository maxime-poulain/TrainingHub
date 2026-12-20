using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

public sealed partial class TrainingSession
{
    private readonly List<TrainerReplacement> _replacements = [];

    /// <summary>Proposals and answers, including earlier assignments.</summary>
    public IReadOnlyCollection<TrainerReplacement> Replacements => _replacements.AsReadOnly();

    /// <summary>Report an absence even if no colleague is known yet. This does not disclose the cause.</summary>
    public Result RequestReplacement(IReadOnlyCollection<TrainingOccurrenceId> selection, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(selection);
        var selected = _occurrences.FindAll(item => selection.Contains(item.Id));
        if (Status != TrainingSessionStatus.Published || selected.Count == 0 || selected.Count != selection.Count
            || selected.Exists(item => item.FirstStart <= now || item.NeedsReplacement))
        {
            return InvalidReplacement();
        }

        foreach (var item in selected)
        {
            item.RequestReplacement();
        }

        return Result.Success();
    }

    internal Result ProposeReplacement(TrainerId candidateId, UserId requestedBy,
        IReadOnlyCollection<TrainingOccurrenceId> selection, DateTimeOffset now, OccurrenceSchedule? schedule,
        Func<IReadOnlyCollection<TrainingOccurrence>, Result> check)
    {
        var selected = _occurrences.FindAll(item => selection.Contains(item.Id));
        if (Status != TrainingSessionStatus.Published || selected.Count == 0 || selected.Count != selection.Count
            || (schedule is not null && selected.Count != 1)
            || selected.Exists(item => (item.FirstStart <= now && (!item.NeedsReplacement || schedule is null))
                || (item.ReplacementTrainerId ?? TrainerId) == candidateId))
        {
            return InvalidReplacement();
        }

        if (_replacements.Exists(other => other.Outcome == TrainerReplacement.Pending && other.ExpiresAt > now
                && other.Selection.Any(selection.Contains)))
        {
            return Result.Failure(ErrorCodes.ConcurrencyConflict, "A colleague is already considering this occurrence.");
        }

        var result = schedule is null ? Result.Success()
            : EnsureTheDurationIsKept(selected[0].Schedule, schedule).Bind(() => EnsureFits(schedule, now, selected[0]));
        return result.Bind(() => check(selected)).Tap(() =>
        {
            foreach (var occurrence in selected)
            {
                occurrence.RequestReplacement();
            }

            var proposal = TrainerReplacement.Invite(candidateId, requestedBy, selected, now, schedule);
            _replacements.Add(proposal);
            Announce(proposal);
        });
    }

    internal Result AnswerReplacement(TrainerReplacementId id, TrainerId candidateId, bool accept,
        DateTimeOffset now, Func<IReadOnlyCollection<TrainingOccurrence>, Result> reserve)
    {
        var proposal = _replacements.Find(item => item.Id == id && item.CandidateId == candidateId);
        if (proposal is null)
        {
            return Result.Failure(ErrorCodes.NotFound, "The invitation was not found.");
        }

        if (proposal.Outcome != TrainerReplacement.Pending)
        {
            return Result.Failure(ErrorCodes.ConcurrencyConflict, "This invitation has ended.");
        }

        var selected = _occurrences.FindAll(item => proposal.Selection.Contains(item.Id));
        if (Status != TrainingSessionStatus.Published || proposal.ExpiresAt <= now
            || selected.Count != proposal.Selection.Count || selected.Exists(item => !item.NeedsReplacement))
        {
            return Finish(proposal, "Expired", now);
        }

        if (!accept)
        {
            return Finish(proposal, "Declined", now);
        }

        var schedule = proposal.ProposedSchedule;
        var result = schedule is null ? Result.Success() : EnsureFits(schedule, now, selected[0]);
        return result.Bind(() => reserve(selected)).Match(() =>
        {
            foreach (var item in selected)
            {
                if (schedule is not null && schedule != item.Schedule)
                {
                    AddDomainEvent(new TrainingOccurrenceRescheduledDomainEvent(
                        Id, TrainingId, item.Id, item.Schedule, schedule, RescheduleReason.Unforeseen));
                }

                item.AssignTo(candidateId == TrainerId ? null : candidateId, schedule);
            }

            return Finish(proposal, TrainerReplacement.Accepted, now);
        }, _ => Finish(proposal, "Unavailable", now));
    }

    /// <summary>Settle outstanding invitations at their exclusive deadline.</summary>
    public Result ExpireReplacements(DateTimeOffset now)
    {
        if (Status == TrainingSessionStatus.Published)
        {
            foreach (var item in _occurrences.Where(item => item.NeedsReplacement
                         && item.PostponedAt is null && item.Schedule.StartsAt <= now))
            {
                item.Postpone(now);
                AddDomainEvent(new TrainerReplacementChangedDomainEvent(
                    Id, TrainingId, null, null, TrainerId, null, ReplacementOutcome.Postponed, item.Schedule));
            }
        }

        foreach (var proposal in _replacements.Where(item => item.Outcome == TrainerReplacement.Pending && item.ExpiresAt <= now))
        {
            proposal.Finish("Expired", now);
            Announce(proposal);
        }

        return Result.Success();
    }

    private Result Finish(TrainerReplacement proposal, string outcome, DateTimeOffset now)
    {
        proposal.Finish(outcome, now);
        Announce(proposal);
        return Result.Success();
    }

    private void Announce(TrainerReplacement proposal)
        => AddDomainEvent(new TrainerReplacementChangedDomainEvent(
            Id, TrainingId, proposal.Id, proposal.CandidateId, TrainerId, proposal.RequestedBy, ReplacementOutcome.FromName(proposal.Outcome),
            proposal.ProposedSchedule ?? _occurrences.Where(item => proposal.Selection.Contains(item.Id))
                .MinBy(item => item.Schedule.StartsAt)!.Schedule));

    private static Result InvalidReplacement()
        => Result.Failure(TrainingSessionErrorCodes.InvalidReplacement, "Select another eligible colleague and future occurrences.");
}
