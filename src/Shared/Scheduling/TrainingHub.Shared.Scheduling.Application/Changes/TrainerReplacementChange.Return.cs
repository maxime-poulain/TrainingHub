using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>One class whose trainer changes, at the time the caller was shown.</summary>
/// <param name="TrainingSessionId">The published session.</param>
/// <param name="OccurrenceId">The class.</param>
/// <param name="ExpectedStart">The start shown when the caller decided.</param>
public sealed record OwnClassRequest(Guid TrainingSessionId, Guid OccurrenceId, DateTimeOffset ExpectedStart);

public sealed partial class TrainerReplacementChange
{
    /// <summary>
    /// The trainer teaches a class no colleague agreed to teach. The administration may undo the report on
    /// their behalf (SES-36).
    /// </summary>
    /// <param name="request">The class and the time shown.</param>
    /// <param name="administration">Whether the administration endpoint asks.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>Success, or why the absence stands.</returns>
    public async Task<Result> TakeBackAbsenceAsync(OwnClassRequest request, bool administration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await WithTheClassShownAsync(request.TrainingSessionId, request.OccurrenceId, request.ExpectedStart, administration,
            async (session, slot) =>
            {
                // A report leaves the time reserved. Only a class its colleague lost or gave up is in no calendar.
                var stored = await calendars.GetByTrainerIdAsync(session.TrainerId, cancellationToken);
                if (stored?.Commitments.Any(item => item.TrainingOccurrenceId == slot.Id) == true)
                {
                    return await SaveTakenBackAsync(session, stored, stored, slot, cancellationToken);
                }

                if (await FindTheTrainersAccountAsync(session, cancellationToken) is not { } account)
                {
                    return Result.Failure(TrainingSessionErrorCodes.InvalidReplacement,
                        "The trainer of this session no longer has an active account, so they cannot teach this class.");
                }

                await using var commitmentLock = await sessions.LockCommitmentsAsync(account, cancellationToken);
                var availabilityResult = await CheckTheTrainersCommitmentsAsync(session, slot, account, cancellationToken);
                var savedResult = await availabilityResult.MatchAsync(
                    async () => await SaveTakenBackAsync(
                        session, stored, stored ?? TrainerCalendar.OpenFor(session.TrainerId), slot, cancellationToken),
                    Result.FailureAsync);
                return await savedResult.MatchAsync(async () =>
                {
                    await commitmentLock.CommitAsync(cancellationToken);
                    return Result.Success();
                }, errors => administration
                    // What else the trainer does at that time is theirs alone.
                    ? ValueTask.FromResult(Changed())
                    : Result.FailureAsync(errors));
            }, cancellationToken);
    }

    /// <summary>
    /// Asks the colleague who agreed to teach a class to give it back. Only the session's trainer may ask,
    /// and only for a class they could teach (SES-37).
    /// </summary>
    /// <param name="request">The class and the time shown.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>Success, or why nothing was asked.</returns>
    public async Task<Result> RequestReturnAsync(OwnClassRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await WithTheClassShownAsync(request.TrainingSessionId, request.OccurrenceId, request.ExpectedStart, administration: false,
            async (session, slot) =>
            {
                var account = UserId.Create(caller.UserId);
                var calendar = await calendars.ReadByTrainerIdAsync(session.TrainerId, cancellationToken)
                    ?? TrainerCalendar.OpenFor(session.TrainerId);
                var now = clock.GetUtcNow();
                var availabilityResult = await CheckTheTrainersCommitmentsAsync(session, slot, account, cancellationToken);
                var result = availabilityResult.Bind(() => session.ExpireReplacements(now)).Bind(() =>
                    TrainingSessionPlanningDomainService.RequestReturn(session, calendar, account, slot.Id, now));
                return await result.MatchAsync(() => SaveAsync(session, cancellationToken), Result.FailureAsync);
            }, cancellationToken);
    }

    /// <summary>
    /// The colleague who agreed to teach a class gives it up. Anybody else, the session's trainer
    /// included, reads that there is no such class (SES-38).
    /// </summary>
    /// <param name="request">The class and the time shown.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>Success, or why they keep the class.</returns>
    public async Task<Result> GiveUpAsync(OwnClassRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await WithTheClassShownAsync(request.TrainingSessionId, request.OccurrenceId, request.ExpectedStart,
            (_, slot) => slot.ReplacementTrainerId?.Value == caller.TrainerId,
            async (session, slot) =>
            {
                var colleague = await calendars.GetByTrainerIdAsync(TrainerId.Create(caller.TrainerId), cancellationToken);
                if (colleague is null)
                {
                    return Changed();
                }

                var now = clock.GetUtcNow();
                var result = session.ExpireReplacements(now).Bind(() =>
                    TrainingSessionPlanningDomainService.GiveUpClass(session, colleague, slot.Id, now));
                return await result.MatchAsync(() =>
                {
                    calendars.Update(colleague);
                    return SaveAsync(session, cancellationToken);
                }, Result.FailureAsync);
            }, cancellationToken);
    }

    private async Task<Result> SaveTakenBackAsync(TrainingSession session, TrainerCalendar? stored, TrainerCalendar calendar,
        TrainingOccurrence slot, CancellationToken cancellationToken)
        => await TrainingSessionPlanningDomainService.TakeBackAbsence(session, calendar, slot.Id, clock.GetUtcNow())
            .MatchAsync(() =>
            {
                Stage(stored, calendar);
                return SaveAsync(session, cancellationToken);
            }, Result.FailureAsync);

    // The trainer asked some time ago. Their other commitments are read again, under the same lock their own
    // enrollments take, before the class becomes theirs.
    private async Task<Result> AnswerReturnAsync(
        TrainingSession session, TrainerReplacement request, bool accept, CancellationToken cancellationToken)
    {
        if (!accept || await FindTheTrainersAccountAsync(session, cancellationToken) is not { } account)
        {
            return await SaveReturnAsync(session, request, accept, available: false, cancellationToken);
        }

        await using var commitmentLock = await sessions.LockCommitmentsAsync(account, cancellationToken);
        var slot = session.Occurrences.Single(item => request.Selection.Contains(item.Id));
        var availabilityResult = await CheckTheTrainersCommitmentsAsync(session, slot, account, cancellationToken);
        var savedResult = await SaveReturnAsync(
            session, request, accept, availabilityResult.Match(() => true, _ => false), cancellationToken);

        // A request that could no longer succeed is closed all the same, so its end is kept too.
        await commitmentLock.CommitAsync(cancellationToken);
        return savedResult;
    }

    private async Task<Result> SaveReturnAsync(
        TrainingSession session, TrainerReplacement request, bool accept, bool available, CancellationToken cancellationToken)
    {
        var colleague = await calendars.GetByTrainerIdAsync(TrainerId.Create(caller.TrainerId), cancellationToken);
        if (colleague is null)
        {
            return Changed();
        }

        var stored = await calendars.GetByTrainerIdAsync(session.TrainerId, cancellationToken);
        var trainer = stored ?? TrainerCalendar.OpenFor(session.TrainerId);
        var result = TrainingSessionPlanningDomainService.AnswerReturn(
            session, colleague, trainer, request.Id, accept, available, clock.GetUtcNow());
        return await result.MatchAsync(async () =>
        {
            if (request.Outcome == "ReturnAccepted")
            {
                calendars.Update(colleague);
                Stage(stored, trainer);
            }

            var savedResult = await SaveAsync(session, cancellationToken);
            return savedResult.Bind(() => request.Outcome is "ReturnExpired" or "ReturnUnavailable" ? Changed() : Result.Success());
        }, Result.FailureAsync);
    }

    private async Task<Result> CheckTheTrainersCommitmentsAsync(
        TrainingSession session, TrainingOccurrence slot, UserId account, CancellationToken cancellationToken)
        => MemberCommitments.Check([slot.Schedule],
            await sessions.GetCommitmentsAsync(account, session.TrainerId, session.Id, cancellationToken));

    private async Task<UserId?> FindTheTrainersAccountAsync(TrainingSession session, CancellationToken cancellationToken)
        => await trainers.FindAsync(session.TrainerId.Value, cancellationToken) is Guid account ? UserId.Create(account) : null;

    private void Stage(TrainerCalendar? stored, TrainerCalendar calendar)
    {
        if (stored is null)
        {
            calendars.Add(calendar);
        }
        else
        {
            calendars.Update(calendar);
        }
    }
}
