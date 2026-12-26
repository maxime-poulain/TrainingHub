using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.Decide;

/// <summary>Keeps a reported comment, or removes the whole answer it belongs to (ADR 0222).</summary>
/// <param name="CommentReportId">The report.</param>
/// <param name="Decision">Kept or removed.</param>
/// <param name="ExpectedVersion">The version the administrator read.</param>
public sealed record DecideCommentReportCommand(
    Guid CommentReportId, string Decision, byte[] ExpectedVersion) : ICommand<Result>;

/// <summary>Runs <see cref="DecideCommentReportCommand"/> through the change both stacks share.</summary>
/// <param name="change">The steps of the moderation of comments.</param>
public sealed class DecideCommentReportCommandHandler(CommentModerationChange change) : ICommandHandler<DecideCommentReportCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(DecideCommentReportCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await change.DecideAsync(request.CommentReportId, request.Decision, request.ExpectedVersion, cancellationToken);
    }
}
