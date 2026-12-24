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

    /// <summary>An explicit postponement immediately supersedes any live invitation for the original appointment.</summary>
    internal Result PostponeWithoutDate(TrainingOccurrenceId id, TrainerId assignedTrainer, DateTimeOffset now, Func<Result> release)
    {
        var occurrence = _occurrences.Find(item => item.Id == id);
        if (occurrence is null)
        {
            return UnknownOccurrence();
        }

        if (Status != TrainingSessionStatus.Published)
        {
            return InvalidReplacement();
        }

        if (occurrence.PostponedAt is not null)
        {
            return Result.Success();
        }

        if (occurrence.FirstStart <= now || (occurrence.ReplacementTrainerId ?? TrainerId) != assignedTrainer)
        {
            return InvalidReplacement();
        }

        return release().Tap(() =>
        {
            // One fact tells the colleague that the class is off and that the question about it is gone (NOT-54).
            var question = EndTheReturnOf(id, now);
            EndInvitationsFor(id, now);
            Postpone(occurrence, now, question: question);
        });
    }

    private void EndInvitationsFor(TrainingOccurrenceId id, DateTimeOffset now)
    {
        // Consent covers a whole selection. No other appointment changes hands when an invitation lapses.
        foreach (var invitation in _replacements.Where(item => item.IsUnanswered && item.Selection.Contains(id)))
        {
            End(invitation, invitation.AsksForAReturn ? ReplacementOutcome.ReturnWithdrawn : ReplacementOutcome.Expired, now);
        }
    }

    private void Postpone(TrainingOccurrence occurrence, DateTimeOffset now,
        TrainerId? calendarToRelease = null, TrainerReplacementId? question = null)
    {
        // Read before the class leaves them: a later date gives it back to its trainer, and nobody could tell.
        var colleague = occurrence.ReplacementTrainerId;
        var first = FirstSchedule;
        occurrence.Postpone(now);
        RenewIfFirstScheduleChanged(first);
        AddDomainEvent(new TrainerReplacementChangedDomainEvent(
            Id, TrainingId, question, colleague, TrainerId, null, ReplacementOutcome.Postponed, occurrence.Schedule, occurrence.Id, calendarToRelease));
    }

    /// <summary>Report an absence even if no colleague is known yet. This does not disclose the cause.</summary>
    public Result RequestReplacement(IReadOnlyCollection<TrainingOccurrenceId> selection, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(selection);
        var selected = _occurrences.FindAll(item => selection.Contains(item.Id));
        if (Status != TrainingSessionStatus.Published || selected.Count == 0 || selected.Count != selection.Count
            || selected.Exists(item => item.FirstStart <= now))
        {
            return InvalidReplacement();
        }

        return EnsureNoColleagueHolds(selected).Bind(() =>
        {
            if (selected.Exists(item => item.NeedsReplacement)
                || _replacements.Exists(request => request.AwaitsAnAnswer(now) && request.Selection.Any(selection.Contains)))
            {
                return InvalidReplacement();
            }

            foreach (var item in selected)
            {
                item.RequestReplacement();
            }

            return Result.Success();
        });
    }

    // One held class refuses the whole selection: a request covers it whole, and so would the answer (ADR 0214).
    private static Result EnsureNoColleagueHolds(List<TrainingOccurrence> selected)
        => selected.Exists(item => item.ReplacementTrainerId is not null)
            ? Result.Failure(TrainingSessionErrorCodes.HeldByAColleague,
                "A colleague already agreed to teach at least one of the selected classes. Remove that class from your "
                + "selection. You can ask someone else if that colleague says they can no longer teach it.")
            : Result.Success();

    /// <summary>Ask one colleague about all selected occurrences after checking the calendar.</summary>
    internal Result ProposeReplacement(TrainerId candidateId, UserId requestedBy,
        IReadOnlyCollection<TrainingOccurrenceId> selection, DateTimeOffset now, OccurrenceSchedule? schedule,
        Func<IReadOnlyCollection<TrainingOccurrence>, Result> check)
    {
        var selected = _occurrences.FindAll(item => selection.Contains(item.Id));

        // The session's trainer is nobody's replacement: they take their absence back, or ask their colleague
        // for the class (ADR 0212).
        if (candidateId == TrainerId || Status != TrainingSessionStatus.Published || selected.Count == 0 || selected.Count != selection.Count
            || (schedule is not null && selected.Count != 1)
            || selected.Exists(item => (item.FirstStart <= now && (!item.NeedsReplacement || schedule is null))
                || (item.PostponedAt is not null && (schedule is null || schedule == item.Schedule))))
        {
            return InvalidReplacement();
        }

        var result = EnsureNoColleagueHolds(selected)
            .Bind(() => _replacements.Exists(other => other.AwaitsAnAnswer(now) && other.Selection.Any(selection.Contains))
                ? Result.Failure(ErrorCodes.ConcurrencyConflict, "A colleague is already considering this occurrence.")
                : Result.Success())
            .Bind(() => schedule is null ? Result.Success()
                : EnsureTheDurationIsKept(selected[0].Schedule, schedule).Bind(() => EnsureFits(schedule, now, selected[0])));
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

    /// <summary>Apply a timely answer only if the complete selection can still be transferred.</summary>
    internal Result AnswerReplacement(TrainerReplacementId id, TrainerId candidateId, bool accept,
        DateTimeOffset now, Func<IReadOnlyCollection<TrainingOccurrence>, Result> reserve)
    {
        var proposal = _replacements.Find(item => item.Id == id && item.CandidateId == candidateId);
        if (proposal is null || ReplacementConsent.AnsweredBy(this, proposal) != candidateId)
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
            return Finish(proposal, ReplacementOutcome.Expired, now);
        }

        if (!accept)
        {
            return Finish(proposal, ReplacementOutcome.Declined, now);
        }

        var schedule = proposal.ProposedSchedule;
        var result = schedule is null || schedule == selected[0].Schedule
            ? Confirm(null)
            : EnsureFits(schedule, now, selected[0]).Bind(() => OccurrenceReschedule.Create(
                selected[0].Schedule, schedule, RescheduleReason.Unforeseen, proposal.RequestedBy, now,
                postponedAt: selected[0].PostponedAt).Match(Confirm, Result.Failure));

        return result.Match(
            () => Finish(proposal, ReplacementOutcome.Accepted, now),
            _ => Finish(proposal, ReplacementOutcome.Unavailable, now));

        Result Confirm(OccurrenceReschedule? move) => reserve(selected).Tap(() =>
        {
            var first = FirstSchedule;
            foreach (var item in selected)
            {
                if (move is not null)
                {
                    item.Reschedule(move);
                    AddDomainEvent(new TrainingOccurrenceRescheduledDomainEvent(
                        Id, TrainingId, item.Id, move.PreviousSchedule, move.NewSchedule, move.Reason));
                }

                item.AssignTo(candidateId == TrainerId ? null : candidateId);
            }

            RenewIfFirstScheduleChanged(first);
        });
    }

    /// <summary>Keep earlier teaching intact when a colleague can no longer teach the next classes.</summary>
    internal Result WithdrawSubstitute(TrainerId trainer, DateTimeOffset now, Func<TrainingOccurrenceId, Result> release)
    {
        if (Status != TrainingSessionStatus.Published)
        {
            return Result.Success();
        }

        foreach (var invitation in _replacements.Where(item => item.CandidateId == trainer && item.IsUnanswered))
        {
            var outcome = invitation.ExpiresAt <= now ? ReplacementOutcome.Expired : ReplacementOutcome.Unavailable;
            End(invitation, invitation.AsksForAReturn ? ReplacementOutcome.ReturnWithdrawn : outcome, now);
        }

        var result = Result.Success();
        foreach (var item in _occurrences.Where(item => item.ReplacementTrainerId == trainer && item.Schedule.StartsAt > now))
        {
            result = result.Bind(() => release(item.Id)).Tap(() =>
            {
                item.AssignTo(null);
                item.RequestReplacement();
                AddDomainEvent(new TrainerReplacementChangedDomainEvent(
                    Id, TrainingId, null, trainer, TrainerId, null, ReplacementOutcome.Unavailable, item.Schedule, item.Id));

                // Nobody is left to give the class back, so the trainer who asked for it only has to confirm.
                foreach (var request in _replacements.Where(request => request.AsksForAReturn && request.Selection.Contains(item.Id)))
                {
                    request.LeaveToItsTrainer();
                    Announce(request);
                }
            });
        }

        return result;
    }

    /// <summary>Settle outstanding invitations at their exclusive deadline.</summary>
    public Result ExpireReplacements(DateTimeOffset now)
    {
        KeepClassesWithTheirColleagues(now);
        if (Status == TrainingSessionStatus.Published)
        {
            foreach (var item in _occurrences.Where(item => item.NeedsReplacement
                         && item.PostponedAt is null && item.Schedule.StartsAt <= now))
            {
                Postpone(item, now, TrainerId);
            }
        }

        ExpireLateInvitations(now);

        return Result.Success();
    }

    private void ExpireLateInvitations(DateTimeOffset now)
    {
        foreach (var proposal in _replacements.Where(item => item.IsUnanswered && item.ExpiresAt <= now))
        {
            End(proposal, proposal.AsksForAReturn ? ReplacementOutcome.ReturnExpired : ReplacementOutcome.Expired, now);
        }
    }

    /// <summary>
    /// Whether a search for a colleague still holds the session as it stands (SES-35).
    /// </summary>
    /// <remarks>
    /// A request holds it while it awaits an answer. So does a class a colleague teaches, or one they lost
    /// and nobody took over since: it is in no calendar. So does an absence whose class lost its date, whose
    /// start passed without a trainer, or that no colleague was ever asked to cover.
    /// A class whose request was declined, expired or could not be taken up holds nothing.
    /// </remarks>
    private bool IsHeldByAReplacement(DateTimeOffset now)
        => _replacements.Exists(request => request.AwaitsAnAnswer(now))
           || _occurrences.Exists(occurrence => occurrence.ReplacementTrainerId is not null
               || (occurrence.NeedsReplacement
                   && (occurrence.AwaitsNewDate || occurrence.FirstStart <= now || WasLastGivenToAColleague(occurrence)
                       || !_replacements.Exists(request => request.Selection.Contains(occurrence.Id)))));

    // Only a request that moved the class says whose it was. One refused, late or withdrawn changed nothing.
    private bool WasLastGivenToAColleague(TrainingOccurrence occurrence)
        => _replacements.Where(request => request.MovedItsClasses && request.Selection.Contains(occurrence.Id))
            .OrderBy(request => request.AnsweredAt).LastOrDefault() is { } last && last.CandidateId != TrainerId;

    // A draft seeks no colleague, and the worker reads published sessions alone: what an ended request
    // left open is closed here, or the session published again would be postponed for want of a trainer.
    private void EndTheSearchForAColleague(DateTimeOffset now)
    {
        ExpireLateInvitations(now);
        foreach (var occurrence in _occurrences.Where(occurrence => occurrence.NeedsReplacement))
        {
            occurrence.AssignTo(null);
        }
    }

    private Result Finish(TrainerReplacement proposal, ReplacementOutcome outcome, DateTimeOffset now)
    {
        End(proposal, outcome, now);
        return Result.Success();
    }

    // A class asked back is announced with the colleague who teaches it: the other party is its trainer.
    private void End(TrainerReplacement proposal, ReplacementOutcome outcome, DateTimeOffset now)
    {
        var colleague = proposal.AsksForAReturn ? ReplacementConsent.ColleagueTeaching(this, proposal) : null;
        proposal.Finish(outcome, now);
        Announce(proposal, colleague);
    }

    private void Announce(TrainerReplacement proposal, TrainerId? colleague = null)
        => AddDomainEvent(new TrainerReplacementChangedDomainEvent(
            Id, TrainingId, proposal.Id, colleague ?? proposal.CandidateId, TrainerId, proposal.RequestedBy, ReplacementOutcome.FromName(proposal.Outcome),
            proposal.ProposedSchedule ?? _occurrences.Where(item => proposal.Selection.Contains(item.Id))
                .MinBy(item => item.Schedule.StartsAt)!.Schedule));

    private static Result InvalidReplacement()
        => Result.Failure(TrainingSessionErrorCodes.InvalidReplacement, "Select another eligible colleague and future occurrences.");
}
