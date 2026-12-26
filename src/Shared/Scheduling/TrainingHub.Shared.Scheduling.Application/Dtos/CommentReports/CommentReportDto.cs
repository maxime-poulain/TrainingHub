namespace TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;

/// <summary>
/// A reported comment, as the administration reads it to decide. It says nothing about who wrote it (ADR 0222).
/// </summary>
public sealed record CommentReportDto
{
    /// <summary>The report.</summary>
    public required Guid Id { get; init; }

    /// <summary>What the comment is about: the trainer or the training.</summary>
    public required string Subject { get; init; }

    /// <summary>What the Catalog calls the training, or <see langword="null"/> when it no longer holds it or retention forgot the session.</summary>
    public string? TrainingTitle { get; init; }

    /// <summary>The comment, as it stands while nobody removed it, or as it was when somebody did.</summary>
    public required string Comment { get; init; }

    /// <summary>The other comment of the same answer, which a removal takes away too, or <see langword="null"/>.</summary>
    public string? OtherComment { get; init; }

    /// <summary>Why it was reported.</summary>
    public required string Ground { get; init; }

    /// <summary>When it was reported first.</summary>
    public required DateTimeOffset ReportedAt { get; init; }

    /// <summary>Whether the report waits, or the comment was kept or removed.</summary>
    public required string Status { get; init; }

    /// <summary>The administrator who decided, or <see langword="null"/> when nobody did or their account states no name.</summary>
    public string? DecidedBy { get; init; }

    /// <summary>When they decided, or <see langword="null"/> while nobody has.</summary>
    public DateTimeOffset? DecidedAt { get; init; }

    /// <summary>Who already looked for whoever wrote the comment, and why, the latest first.</summary>
    public required IReadOnlyList<AuthorSearchDto> Searches { get; init; }

    /// <summary>The version a decision is taken on.</summary>
    public required byte[] RowVersion { get; init; }
}

/// <summary>One search for whoever wrote a removed comment, without its answer.</summary>
public sealed record AuthorSearchDto
{
    /// <summary>The administrator who asked, or <see langword="null"/> when their account states no name.</summary>
    public string? RequestedBy { get; init; }

    /// <summary>When they asked.</summary>
    public required DateTimeOffset RequestedAt { get; init; }

    /// <summary>Why they asked.</summary>
    public required string Reason { get; init; }
}
