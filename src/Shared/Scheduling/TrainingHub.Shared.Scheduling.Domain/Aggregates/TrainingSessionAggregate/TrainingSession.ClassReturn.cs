using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

public sealed partial class TrainingSession
{
    /// <summary>
    /// The trainer is to teach the class after all. A colleague asked and still silent is told they are no
    /// longer needed, and the other classes of that request still need a trainer (SES-36).
    /// </summary>
    /// <param name="id">The class whose absence is taken back.</param>
    /// <param name="now">The present instant. The class's first start is too late.</param>
    /// <param name="reserve">Makes sure the class is in the trainer's calendar.</param>
    /// <returns>Success, or the rule that refused it.</returns>
    internal Result TakeBackAbsence(TrainingOccurrenceId id, DateTimeOffset now, Func<TrainingOccurrence, Result> reserve)
        => DecideWhoTeaches(id, now, occurrence =>
        {
            if (!occurrence.NeedsReplacement || occurrence.AwaitsNewDate || occurrence.ReplacementTrainerId is not null)
            {
                return ClassChanged();
            }

            return reserve(occurrence).Tap(() =>
            {
                ExpireLateInvitations(now);
                foreach (var request in _replacements.Where(item => item.IsUnanswered && item.Selection.Contains(id)))
                {
                    End(request, ReplacementOutcome.Withdrawn, now);
                }

                occurrence.AssignTo(null);
                AddDomainEvent(new TrainerReplacementChangedDomainEvent(
                    Id, TrainingId, null, null, TrainerId, null, ReplacementOutcome.TakenBack, occurrence.Schedule, occurrence.Id));
            });
        });

    /// <summary>
    /// Asks the colleague who agreed to teach a class to give it back. They stay its trainer until they
    /// agree, so a silence never leaves the class without one (SES-37).
    /// </summary>
    /// <param name="id">The class asked back.</param>
    /// <param name="requestedBy">The account of the session's trainer.</param>
    /// <param name="now">The present instant. The class's first start is too late.</param>
    /// <param name="check">Whether the class still fits the trainer's calendar.</param>
    /// <returns>Success, or the rule that refused it.</returns>
    internal Result RequestReturn(
        TrainingOccurrenceId id, UserId requestedBy, DateTimeOffset now, Func<TrainingOccurrence, Result> check)
        => DecideWhoTeaches(id, now, occurrence =>
        {
            if (occurrence.ReplacementTrainerId is not { } colleague
                || _replacements.Exists(other => other.AwaitsAnAnswer(now) && other.Selection.Contains(id)))
            {
                return ClassChanged();
            }

            return check(occurrence).Tap(() =>
            {
                // An absence reported again after the colleague agreed no longer holds once the trainer wants the class.
                occurrence.AssignTo(colleague);
                var request = TrainerReplacement.AskBack(TrainerId, requestedBy, occurrence, now);
                _replacements.Add(request);
                Announce(request, colleague);
            });
        });

    /// <summary>Applies the colleague's answer. The class changes hands only if they agree and it still fits the trainer's calendar.</summary>
    /// <param name="id">The request answered.</param>
    /// <param name="colleague">The colleague who teaches the class.</param>
    /// <param name="accept">Whether they give the class back.</param>
    /// <param name="now">The present instant. The class's first start is too late.</param>
    /// <param name="handOver">Moves the class from one calendar to the other.</param>
    /// <returns>Success with the outcome on the request, or why there is nothing to answer.</returns>
    internal Result AnswerReturn(
        TrainerReplacementId id, TrainerId colleague, bool accept, DateTimeOffset now, Func<TrainingOccurrence, Result> handOver)
    {
        var request = _replacements.Find(item => item.Id == id && item.CandidateId == TrainerId);
        if (request is null || ReplacementConsent.AnsweredBy(this, request) != colleague)
        {
            return Result.Failure(ErrorCodes.NotFound, "The request was not found.");
        }

        if (!request.AsksForAReturn)
        {
            return ClassChanged();
        }

        if (Status != TrainingSessionStatus.Published || !request.AwaitsAnAnswer(now))
        {
            End(request, ReplacementOutcome.ReturnExpired, now);
            return Result.Success();
        }

        if (!accept)
        {
            End(request, ReplacementOutcome.ReturnDeclined, now);
            return Result.Success();
        }

        var occurrence = _occurrences.Single(item => request.Selection.Contains(item.Id));
        return handOver(occurrence).Match(
            () =>
            {
                End(request, ReplacementOutcome.ReturnAccepted, now);
                occurrence.AssignTo(null);
                return Result.Success();
            },
            _ =>
            {
                End(request, ReplacementOutcome.ReturnUnavailable, now);
                return Result.Success();
            });
    }

    private Result DecideWhoTeaches(TrainingOccurrenceId id, DateTimeOffset now, Func<TrainingOccurrence, Result> decide)
    {
        if (_occurrences.Find(item => item.Id == id) is not { } occurrence)
        {
            return UnknownOccurrence();
        }

        if (Status != TrainingSessionStatus.Published)
        {
            return InvalidReplacement();
        }

        return occurrence.FirstStart <= now
            ? Result.Failure(TrainingSessionErrorCodes.TrainerSettled, "This class has begun. Its trainer can no longer change.")
            : decide(occurrence);
    }

    // Before ADR 0212 a trainer could invite themselves to a class their colleague had agreed to teach. Such an
    // invitation, stored by that version, ends without moving the class, and the colleague teaches it as agreed.
    private void EndSelfInvitations(DateTimeOffset now)
    {
        foreach (var request in _replacements.Where(item => item.Outcome == TrainerReplacement.Pending
                     && ReplacementConsent.AnsweredBy(this, item) is null))
        {
            foreach (var occurrence in _occurrences.Where(item => item.ReplacementTrainerId is not null && request.Selection.Contains(item.Id)))
            {
                occurrence.AssignTo(occurrence.ReplacementTrainerId);
            }

            End(request, ReplacementOutcome.Expired, now);
        }
    }

    private static Result ClassChanged()
        => Result.Failure(ErrorCodes.ConcurrencyConflict, "Who teaches this class has changed.");
}
