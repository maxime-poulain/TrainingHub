using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate;

/// <summary>
/// An administrator's search for who wrote a comment that was removed: who asked, when and why (ADR 0222).
/// </summary>
/// <remarks>
/// It never holds the author, only the removed answer. What it answers is read from there each time, so nothing is left
/// to find once the account is erased, and the record of the search remains.
/// </remarks>
public sealed class AuthorSearch : AggregateRoot<AuthorSearchId>
{
    /// <summary>The answer that was removed, named by value.</summary>
    public RemovedAnswerId RemovedAnswerId { get; private set; }

    /// <summary>The administrator who asked.</summary>
    public UserId RequestedBy { get; private set; }

    /// <summary>When they asked.</summary>
    public DateTimeOffset RequestedAt { get; private set; }

    /// <summary>Why they asked.</summary>
    public SearchReason Reason { get; private set; } = null!;

    private AuthorSearch(AuthorSearchId id, RemovedAnswerId removedAnswerId, UserId requestedBy, DateTimeOffset requestedAt)
        : base(id)
    {
        RemovedAnswerId = removedAnswerId;
        RequestedBy = requestedBy;
        RequestedAt = requestedAt;
    }

    /// <summary>Records a search for the author of a removed comment.</summary>
    /// <param name="id">The identifier of the search.</param>
    /// <param name="removed">The removed answer that held the comment.</param>
    /// <param name="requestedBy">The administrator who asks.</param>
    /// <param name="reason">Why they ask.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// The search, or a refusal when retention had already forgotten who gave the answer.
    /// </returns>
    public static Result<AuthorSearch> Record(
        AuthorSearchId id,
        RemovedAnswer removed,
        UserId requestedBy,
        SearchReason reason,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(removed);
        ArgumentNullException.ThrowIfNull(requestedBy);
        ArgumentNullException.ThrowIfNull(reason);

        return removed.Author is null
            ? Result<AuthorSearch>.Failure(AuthorSearchErrorCodes.AuthorForgotten,
                "TrainingHub no longer knows who wrote this comment.")
            : Result<AuthorSearch>.Success(new AuthorSearch(id, removed.Id, requestedBy, now) { Reason = reason });
    }
}
