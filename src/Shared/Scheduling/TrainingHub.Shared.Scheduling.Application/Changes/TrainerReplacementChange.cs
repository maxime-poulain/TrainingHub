using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>One proposal covers the selected occurrences. An alternative date applies to a single occurrence.</summary>
public sealed record ReplacementProposalRequest(
    Guid TrainingSessionId, Guid? CandidateId, IReadOnlyList<Guid> OccurrenceIds,
    DateOnly? Day, TimeOnly? StartsAt, TimeOnly? EndsAt, bool QualificationConfirmed = false);

/// <summary>The appointment the caller confirmed can no longer go ahead.</summary>
public sealed record PostponeOccurrenceRequest(Guid TrainingSessionId, Guid OccurrenceId, DateTimeOffset ExpectedStart);

/// <summary>Record a colleague's answer and update the session and every affected calendar in a single save.</summary>
public sealed partial class TrainerReplacementChange(
    ITrainingSessionRepository sessions,
    ITrainerCalendarRepository calendars,
    IEnrollmentRepository enrollments,
    IActiveTrainerAccountQuery trainers,
    IAccountVerificationQuery accounts,
    ICurrentUserService caller,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>The administration endpoint alone can act on behalf of another trainer.</summary>
    public async Task<Result> ProposeAsync(ReplacementProposalRequest proposal, bool administration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        if (proposal.TrainingSessionId == Guid.Empty || proposal.CandidateId == Guid.Empty
            || proposal.OccurrenceIds is not { Count: > 0 } || proposal.OccurrenceIds.Contains(Guid.Empty))
        {
            return Invalid();
        }

        var session = await sessions.GetPublishedAsync(TrainingSessionId.Create(proposal.TrainingSessionId), cancellationToken);
        var selection = proposal.OccurrenceIds.Select(id => TrainingOccurrenceId.Create(id)).ToList();
        if (session is null || (!administration && session.TrainerId.Value != caller.TrainerId))
        {
            return Missing();
        }

        if (proposal.CandidateId is null)
        {
            if (proposal is not { Day: null, StartsAt: null, EndsAt: null })
            {
                return Invalid();
            }

            return await session.RequestReplacement(selection, clock.GetUtcNow()).MatchAsync(
                () => SaveAsync(session, cancellationToken), Result.FailureAsync);
        }

        var colleague = TrainerId.Create(proposal.CandidateId.Value);
        if (!proposal.QualificationConfirmed || !await EligibleAsync(session, colleague, cancellationToken))
        {
            return Invalid();
        }

        var candidate = await calendars.ReadByTrainerIdAsync(colleague, cancellationToken) ?? TrainerCalendar.OpenFor(colleague);
        var now = clock.GetUtcNow();
        var result = session.ExpireReplacements(now).Bind(() =>
        {
            if (proposal is { Day: null, StartsAt: null, EndsAt: null })
            {
                return Propose(null);
            }

            return proposal is { Day: { } day, StartsAt: { } start, EndsAt: { } end }
                ? OccurrenceSchedule.CreateInBrusselsTime(day, start, end).Match(Propose, Result.Failure)
                : Invalid();
        });
        return await result.MatchAsync(() => SaveAsync(session, cancellationToken), Result.FailureAsync);

        Result Propose(OccurrenceSchedule? schedule) => TrainingSessionPlanningDomainService.ProposeReplacement(
            session, candidate, UserId.Create(caller.UserId), selection, now, schedule);
    }

    /// <summary>Postpone a known appointment immediately, even when nobody has proposed a substitute.</summary>
    public async Task<Result> PostponeAsync(PostponeOccurrenceRequest request, bool administration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await WithTheClassShownAsync(request.TrainingSessionId, request.OccurrenceId, request.ExpectedStart, administration,
            async (session, slot) =>
            {
                var calendar = await calendars.GetByTrainerIdAsync(slot.ReplacementTrainerId ?? session.TrainerId, cancellationToken);
                if (calendar is null)
                {
                    return Changed();
                }

                var result = TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, slot.Id, clock.GetUtcNow());
                return await result.MatchAsync(() =>
                {
                    calendars.Update(calendar);
                    return SaveAsync(session, cancellationToken);
                }, Result.FailureAsync);
            }, cancellationToken);
    }

    private Task<Result> WithTheClassShownAsync(Guid sessionId, Guid occurrenceId, DateTimeOffset expectedStart, bool administration,
        Func<TrainingSession, TrainingOccurrence, Task<Result>> decide, CancellationToken cancellationToken)
        => WithTheClassShownAsync(sessionId, occurrenceId, expectedStart,
            (session, _) => administration || session.TrainerId.Value == caller.TrainerId, decide, cancellationToken);

    // The caller decides about the class they were shown. Its time is part of what they confirmed.
    private async Task<Result> WithTheClassShownAsync(Guid sessionId, Guid occurrenceId, DateTimeOffset expectedStart,
        Func<TrainingSession, TrainingOccurrence, bool> mayDecide,
        Func<TrainingSession, TrainingOccurrence, Task<Result>> decide, CancellationToken cancellationToken)
    {
        if (sessionId == Guid.Empty || occurrenceId == Guid.Empty || expectedStart == default)
        {
            return Invalid();
        }

        var session = await sessions.GetPublishedAsync(TrainingSessionId.Create(sessionId), cancellationToken);
        if (session?.Occurrences.SingleOrDefault(item => item.Id.Value == occurrenceId) is not { } slot || !mayDecide(session, slot))
        {
            return Missing();
        }

        return slot.Schedule.StartsAt == expectedStart ? await decide(session, slot) : Changed();
    }

    /// <summary>Only the trainer asked can consent (ADR 0212). A stale invitation is settled without transferring any time.</summary>
    public async Task<Result> AnswerAsync(Guid trainingSessionId, Guid proposalId, bool accept, CancellationToken cancellationToken)
    {
        if (trainingSessionId == Guid.Empty || proposalId == Guid.Empty)
        {
            return Invalid();
        }

        var session = await sessions.GetPublishedAsync(TrainingSessionId.Create(trainingSessionId), cancellationToken);
        var proposal = session?.Replacements.SingleOrDefault(item => item.Id.Value == proposalId);
        if (session is null || proposal is null || ReplacementConsent.AnsweredBy(session, proposal)?.Value != caller.TrainerId)
        {
            return Missing();
        }

        if (proposal.CandidateId.Value != caller.TrainerId)
        {
            return await AnswerReturnAsync(session, proposal, accept, cancellationToken);
        }

        var account = UserId.Create(caller.UserId);
        await using var commitmentLock = await sessions.LockCommitmentsAsync(account, cancellationToken);
        var eligible = accept && await EligibleAsync(session, proposal.CandidateId, cancellationToken);
        var now = clock.GetUtcNow();
        var availabilityResult = Result.Success();
        if (eligible && proposal.Outcome == TrainerReplacement.Pending && now < proposal.ExpiresAt)
        {
            var commitments = await sessions.GetCommitmentsAsync(account, proposal.CandidateId, session.Id, cancellationToken);
            var selected = session.Occurrences.Where(item => proposal.Selection.Contains(item.Id)).ToList();
            availabilityResult = MemberCommitments.Check(selected.Select(item => proposal.ProposedSchedule ?? item.Schedule), commitments);

            // Each occurrence is held in its own room, and rooms are always locked in one order.
            foreach (var booking in selected.GroupBy(item => RoomReservation.RoomOf(session, item))
                         .Where(booking => booking.Key is not null).OrderBy(booking => booking.Key!.Value, StringComparer.Ordinal))
            {
                var room = booking.Key!;
                // The enclosing account transaction owns both locks until the answer is saved.
                await using var roomLock = await sessions.LockRoomAsync(room, cancellationToken);
                availabilityResult = await availabilityResult.MatchAsync(
                    async () => await RoomReservation.CheckAsync(sessions, session, room,
                        booking.Select(item => proposal.ProposedSchedule ?? item.Schedule), cancellationToken),
                    Result.FailureAsync);
            }
        }

        return await availabilityResult.MatchAsync(async () =>
        {
            var savedResult = await ApplyAnswerAsync(session, proposal, account, accept, eligible, now, cancellationToken);
            return await savedResult.MatchAsync(async () =>
            {
                await commitmentLock.CommitAsync(cancellationToken);
                return proposal.Outcome is "Expired" or "Unavailable" ? Changed() : Result.Success();
            }, Result.FailureAsync);
        }, Result.FailureAsync);
    }

    private async Task<Result> ApplyAnswerAsync(TrainingSession session, TrainerReplacement proposal, UserId account,
        bool accept, bool eligible, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var stored = await calendars.GetByTrainerIdAsync(proposal.CandidateId, cancellationToken);
        var candidate = stored ?? TrainerCalendar.OpenFor(proposal.CandidateId);
        var previous = new Dictionary<TrainerId, TrainerCalendar>();
        foreach (var id in session.Occurrences.Where(item => proposal.Selection.Contains(item.Id))
                     .Select(item => item.ReplacementTrainerId ?? session.TrainerId).Distinct())
        {
            if (eligible && await calendars.GetByTrainerIdAsync(id, cancellationToken) is { } calendar)
            {
                previous.Add(id, calendar);
            }
        }

        var result = TrainingSessionPlanningDomainService.AnswerReplacement(
            session, candidate, proposal.Id, accept, eligible, previous, now, account);
        return await result.Bind(() => session.ExpireReplacements(now)).MatchAsync(async () =>
        {
            if (proposal.Outcome == TrainerReplacement.Accepted)
            {
                Stage(stored, candidate);
                foreach (var calendar in previous.Values)
                {
                    calendars.Update(calendar);
                }
            }

            return await SaveAsync(session, cancellationToken);
        }, Result.FailureAsync);
    }

    private async Task<bool> EligibleAsync(TrainingSession session, TrainerId trainer, CancellationToken cancellationToken)
        => await trainers.FindAsync(trainer.Value, cancellationToken) is Guid account
            && await accounts.IsVerifiedAsync(account, cancellationToken)
            && !await enrollments.HoldsASeatAsync(session.Id, UserId.Create(account), cancellationToken);

    private async ValueTask<Result> SaveAsync(TrainingSession session, CancellationToken cancellationToken)
    {
        sessions.Update(session);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (Exception exception) when (exception is ConcurrencyConflictException or UniqueConstraintViolationException)
        {
            return Changed();
        }
    }

    private static Result Invalid() => Result.Failure(TrainingSessionErrorCodes.InvalidReplacement,
        "Select another eligible colleague and future occurrences. Only one occurrence can change date at a time.");
    private static Result Missing() => Result.Failure(ErrorCodes.NotFound, "Assignment not found.");
    private static Result Changed() => Result.Failure(ErrorCodes.ConcurrencyConflict, "The invitation or availability changed.");
}
