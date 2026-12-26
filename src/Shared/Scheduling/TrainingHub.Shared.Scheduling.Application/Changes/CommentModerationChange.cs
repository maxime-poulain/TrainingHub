using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>
/// Reporting a comment, deciding about it and looking for its author, once for both stacks (ADR 0222,
/// ADR 0225).
/// </summary>
/// <remarks>
/// The removal of an answer is the one step that is published, because its author is warned. The fact names the removed
/// answer and never them.
/// </remarks>
public sealed class CommentModerationChange(
    IFeedbackAnswerRepository answers,
    IRemovedAnswerRepository removedAnswers,
    IFeedbackRightRepository rights,
    IAuthorSearchRepository searches,
    ICurrentUserService caller,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider clock)
{
    private const string CommentChanged =
        "This comment changed at the same time, so this request was not recorded. Read the comment again, then try again.";

    /// <summary>Reports a comment. Anybody who can read it may, without an account.</summary>
    /// <param name="commentId">The comment, as its readers know it.</param>
    /// <param name="ground">Why it is reported.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, also when the comment already waits for a decision, or why the report was refused.</returns>
    public async Task<Result> ReportAsync(Guid commentId, string ground, CancellationToken cancellationToken)
        => await ReportGround.Choose(ground).MatchAsync(
            async chosen =>
            {
                var id = FeedbackCommentId.Create(commentId);
                if (await answers.GetByCommentAsync(id, cancellationToken) is not { } answer)
                {
                    return Result.Failure(ErrorCodes.NotFound, "This comment no longer exists.");
                }

                var before = answer.Reports.Count;
                return await answer.ReportComment(id, chosen, clock.GetUtcNow()).MatchAsync(
                    async () =>
                    {
                        // A comment that already waits is not written again. Otherwise anybody could keep changing the
                        // version the administration is about to decide on.
                        if (answer.Reports.Count == before)
                        {
                            return Result.Success();
                        }

                        answers.Update(answer);
                        return await SaveAsync(cancellationToken);
                    },
                    Result.FailureAsync);
            },
            Result.FailureAsync);

    /// <summary>
    /// Keeps a reported comment, or removes the whole answer it belongs to, which warns its author.
    /// </summary>
    /// <param name="commentReportId">The report.</param>
    /// <param name="decision">Kept or removed.</param>
    /// <param name="expectedVersion">The version the administrator read.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why nothing was decided.</returns>
    public async Task<Result> DecideAsync(
        Guid commentReportId, string decision, byte[] expectedVersion, CancellationToken cancellationToken)
        => await ReportStatus.Decide(decision).MatchAsync(
            async chosen =>
            {
                var id = CommentReportId.Create(commentReportId);
                if (await answers.GetByReportAsync(id, cancellationToken) is not { } answer)
                {
                    return await RemovedAsync(commentReportId, cancellationToken) is null
                        ? Result.Failure(ErrorCodes.NotFound, "This report no longer exists.")
                        : Result.Failure(FeedbackAnswerErrorCodes.ReportAlreadyDecided,
                            "An administrator already decided about this comment.");
                }

                if (!answer.IsAtVersion(expectedVersion))
                {
                    return Result.Failure(ErrorCodes.ConcurrencyConflict, CommentChanged);
                }

                var administrator = UserId.Create(caller.UserId);
                var now = clock.GetUtcNow();
                if (chosen == ReportStatus.Kept)
                {
                    return await answer.KeepComment(id, administrator, now)
                        .Tap(() => answers.Update(answer))
                        .MatchAsync(async () => await SaveAsync(cancellationToken), Result.FailureAsync);
                }

                return await RemovedAnswer.Replace(answer, id, administrator, now).MatchAsync(
                    async removed =>
                    {
                        answers.Delete(answer);
                        removedAnswers.Add(removed);
                        return await (await WarnAuthorAsync(removed, cancellationToken))
                            .MatchAsync(async () => await SaveAsync(cancellationToken), Result.FailureAsync);
                    },
                    Result.FailureAsync);
            },
            Result.FailureAsync);

    /// <summary>Records a search for the author of a removed comment. Its answer is read afterward.</summary>
    /// <param name="authorSearchId">The identifier of the search.</param>
    /// <param name="commentReportId">The report of the comment.</param>
    /// <param name="reason">Why the administrator asks.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the search was refused.</returns>
    public async Task<Result> SearchAuthorAsync(
        AuthorSearchId authorSearchId, Guid commentReportId, string reason, CancellationToken cancellationToken)
        => await SearchReason.Create(reason).MatchAsync(
            async why =>
            {
                if (await RemovedAsync(commentReportId, cancellationToken) is not { } removed)
                {
                    return await answers.GetByReportAsync(CommentReportId.Create(commentReportId), cancellationToken) is null
                        ? Result.Failure(ErrorCodes.NotFound, "This report no longer exists.")
                        : Result.Failure(AuthorSearchErrorCodes.CommentNotRemoved,
                            "Only the author of a removed comment can be found.");
                }

                return await AuthorSearch.Record(
                        authorSearchId, removed, UserId.Create(caller.UserId), why, clock.GetUtcNow())
                    .MatchAsync(
                        async search =>
                        {
                            searches.Add(search);
                            await unitOfWork.SaveChangesAsync(cancellationToken);
                            return Result.Success();
                        },
                        Result.FailureAsync);
            },
            Result.FailureAsync);

    // The warning leaves in the save of the removal, under the version of the author's right to answer. Of two removals that
    // read the same warnings, the second is refused, whatever number it would have given.
    private async Task<Result> WarnAuthorAsync(RemovedAnswer removed, CancellationToken cancellationToken)
    {
        if (removed.AuthorIsForgotten)
        {
            return Result.Success();
        }

        return await rights.GetByAuthorOfAsync(removed, cancellationToken) is { } right
            ? right.Warn(removed).Tap(() => rights.Update(right))
            : FeedbackRight.OpenWith(removed).Tap(rights.Add).Match(_ => Result.Success(), Result.Failure);
    }

    private Task<RemovedAnswer?> RemovedAsync(Guid commentReportId, CancellationToken cancellationToken)
        => removedAnswers.GetByIdAsync(RemovedAnswerId.Create(commentReportId), cancellationToken);

    private async Task<Result> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (Exception exception) when (exception is ConcurrencyConflictException or UniqueConstraintViolationException)
        {
            // Somebody reported, decided, rewrote or deleted the same comment first, or another answer of the same author
            // was removed at this very moment and warned them too. Nothing of this request was kept.
            return Result.Failure(ErrorCodes.ConcurrencyConflict, CommentChanged);
        }
    }
}
