using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;

/// <summary>
/// A comment somebody finds insulting or discriminatory, waiting for the administration or kept by it.
/// </summary>
/// <remarks>
/// It goes with its answer: once the author deletes it, no decision is left to take and nothing leads back to them
/// (ADR 0222). A removal takes the answer away with it. It does not say who reported the comment, since a visitor has no account.
/// </remarks>
public sealed class CommentReport : Entity<CommentReportId>
{
    /// <summary>Which of the two comments was reported.</summary>
    public ReviewSubject Subject { get; private set; }

    /// <summary>Why it was reported first. Whoever reports it again meanwhile adds nothing.</summary>
    public ReportGround Ground { get; private set; }

    /// <summary>When it was reported first.</summary>
    public DateTimeOffset ReportedAt { get; private set; }

    /// <summary>Where the report stands.</summary>
    public ReportStatus Status { get; private set; } = ReportStatus.Pending;

    /// <summary>The administrator who kept the comment, or <see langword="null"/> while nobody has.</summary>
    public UserId? DecidedBy { get; private set; }

    /// <summary>When they decided, or <see langword="null"/> while nobody has.</summary>
    public DateTimeOffset? DecidedAt { get; private set; }

    private CommentReport(CommentReportId id, ReviewSubject subject, ReportGround ground, DateTimeOffset reportedAt)
        : base(id)
    {
        Subject = subject;
        Ground = ground;
        ReportedAt = reportedAt;
    }

    internal static CommentReport Open(ReviewSubject subject, ReportGround ground, DateTimeOffset now)
        => new(CommentReportId.Generate(), subject, ground, now);

    internal void Keep(UserId decidedBy, DateTimeOffset now)
    {
        Status = ReportStatus.Kept;
        DecidedBy = decidedBy;
        DecidedAt = now;
    }
}
