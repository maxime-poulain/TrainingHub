using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.Report;

/// <summary>Reports a comment on behalf of whoever reads it (ADR 0222).</summary>
/// <param name="CommentId">The comment, as its readers know it.</param>
/// <param name="Ground">Why it is reported.</param>
public sealed record ReportCommentCommand(Guid CommentId, string Ground) : ICommand<Result>;

/// <summary>Runs <see cref="ReportCommentCommand"/> through the change both stacks share.</summary>
/// <param name="change">The steps of the moderation of comments.</param>
public sealed class ReportCommentCommandHandler(CommentModerationChange change) : ICommandHandler<ReportCommentCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(ReportCommentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await change.ReportAsync(request.CommentId, request.Ground, cancellationToken);
    }
}
