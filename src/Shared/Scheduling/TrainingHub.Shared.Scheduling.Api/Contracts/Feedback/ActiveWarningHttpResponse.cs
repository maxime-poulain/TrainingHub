namespace TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;

/// <summary>A warning that still counts. It repeats none of the words removed.</summary>
public sealed class ActiveWarningHttpResponse
{
    /// <summary>When the administration removed the answer.</summary>
    public required DateTimeOffset DecidedAt { get; init; }

    /// <summary>The first instant at which the warning no longer counts.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>Why the comment was removed: <c>Insulting</c> or <c>Discriminatory</c>.</summary>
    public required string Ground { get; init; }
}
