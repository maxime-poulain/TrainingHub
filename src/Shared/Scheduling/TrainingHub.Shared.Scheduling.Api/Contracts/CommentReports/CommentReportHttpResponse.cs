namespace TrainingHub.Shared.Scheduling.Api.Contracts.CommentReports;

/// <summary>A reported comment, as the administration reads it. It says nothing about who wrote it.</summary>
public sealed class CommentReportHttpResponse
{
    /// <summary>The report.</summary>
    public required Guid Id { get; init; }

    /// <summary>What the comment is about: <c>Trainer</c> or <c>Training</c>.</summary>
    public required string Subject { get; init; }

    /// <summary>What the catalog calls the training, or null when it no longer holds it.</summary>
    public string? TrainingTitle { get; init; }

    /// <summary>The comment, as it stands, or as it was when it was removed.</summary>
    public required string Comment { get; init; }

    /// <summary>The other comment of the same answer, which a removal takes away too, or null.</summary>
    public string? OtherComment { get; init; }

    /// <summary>Why it was reported: <c>Insulting</c> or <c>Discriminatory</c>.</summary>
    public required string Ground { get; init; }

    /// <summary>When it was reported first.</summary>
    public required DateTimeOffset ReportedAt { get; init; }

    /// <summary>Where the report stands: <c>Pending</c>, <c>Kept</c> or <c>Removed</c>.</summary>
    public required string Status { get; init; }

    /// <summary>The administrator who decided, or null when nobody did or their account states no name.</summary>
    public string? DecidedBy { get; init; }

    /// <summary>When they decided, or null while nobody has.</summary>
    public DateTimeOffset? DecidedAt { get; init; }

    /// <summary>The searches made for whoever wrote the comment, the latest first, without what they answered.</summary>
    public required IReadOnlyList<AuthorSearchHttpResponse> Searches { get; init; }
}

/// <summary>One recorded search for whoever wrote a removed comment.</summary>
public sealed class AuthorSearchHttpResponse
{
    /// <summary>The administrator who asked, or null when their account states no name.</summary>
    public string? RequestedBy { get; init; }

    /// <summary>When they asked.</summary>
    public required DateTimeOffset RequestedAt { get; init; }

    /// <summary>Why they asked.</summary>
    public required string Reason { get; init; }
}
