using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate;

/// <summary>
/// Everything that can go wrong with a search for the author of a comment, named by the aggregate that owns the
/// rule (ADR 0015).
/// </summary>
public static class AuthorSearchErrorCodes
{
    /// <summary>The reason says nothing or too much.</summary>
    public static readonly ErrorCode InvalidReason = new("AuthorSearch.InvalidReason");

    /// <summary>The comment was not removed.</summary>
    public static readonly ErrorCode CommentNotRemoved = new("AuthorSearch.CommentNotRemoved");

    /// <summary>Retention already forgot who wrote the comment.</summary>
    public static readonly ErrorCode AuthorForgotten = new("AuthorSearch.AuthorForgotten");
}
