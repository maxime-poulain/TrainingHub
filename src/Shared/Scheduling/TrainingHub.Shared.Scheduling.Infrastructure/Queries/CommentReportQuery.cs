using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Reads the reported comments with the names of the administrators who dealt with them (ADR 0222).</summary>
/// <remarks>It selects columns and never the author, so nothing here can hand them on by accident.</remarks>
public sealed class CommentReportQuery(SchedulingDbContext context, ITrainingTitleQuery titles, IAccountNameStore names)
    : ICommentReportQuery
{
    /// <inheritdoc />
    public async Task<PagedResult<CommentReportDto>> GetPageAsync(
        string? status, PageRequest paging, CancellationToken cancellationToken = default)
    {
        var wanted = string.IsNullOrWhiteSpace(status) ? ReportStatus.Pending : ReportStatus.FromName(status);
        var ordered = wanted switch
        {
            _ when wanted == ReportStatus.Pending => Reported(report => report.Status == wanted)
                .OrderBy(row => row.ReportedAt).ThenBy(row => row.ReportId),
            _ when wanted == ReportStatus.Kept => Reported(report => report.Status == wanted)
                .OrderByDescending(row => row.DecidedAt).ThenBy(row => row.ReportId),
            _ => Removed().OrderByDescending(row => row.DecidedAt).ThenBy(row => row.RemovedId)
        };
        var page = await ordered.ToPagedResultAsync(paging, cancellationToken).ConfigureAwait(false);
        var described = await DescribeAsync(page.Items, cancellationToken).ConfigureAwait(false);

        return page.Map(row => described[row.Id]);
    }

    /// <inheritdoc />
    public async Task<CommentReportDto?> GetByIdAsync(Guid commentReportId, CancellationToken cancellationToken = default)
    {
        var reportId = CommentReportId.Create(commentReportId);
        var removedId = RemovedAnswerId.Create(commentReportId);
        var row = await Reported(report => report.Id == reportId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? await Removed().FirstOrDefaultAsync(removed => removed.RemovedId == removedId, cancellationToken).ConfigureAwait(false);

        return row is null ? null : (await DescribeAsync([row], cancellationToken).ConfigureAwait(false))[commentReportId];
    }

    // The reports of the comments still readable, whether they wait or were kept.
    private IQueryable<Row> Reported(Expression<Func<CommentReport, bool>> asked)
        => from answer in context.FeedbackAnswers.AsNoTracking()
           from report in answer.Reports.AsQueryable().Where(asked)
           select new Row
           {
               ReportId = report.Id,
               Subject = report.Subject,
               Ground = report.Ground,
               ReportedAt = report.ReportedAt,
               Status = report.Status,
               DecidedBy = report.DecidedBy,
               DecidedAt = report.DecidedAt,
               TrainerComment = answer.TrainerReview.Comment,
               TrainingComment = answer.TrainingReview.Comment,
               RowVersion = answer.RowVersion,
               TrainingId = context.TrainingSessions
                   .Where(session => session.Id == answer.TrainingSessionId)
                   .Select(session => session.TrainingId)
                   .FirstOrDefault()
           };

    private IQueryable<Row> Removed()
        => context.RemovedAnswers.AsNoTracking().Select(removed => new Row
        {
            RemovedId = removed.Id,
            Subject = removed.Subject,
            Ground = removed.Ground,
            ReportedAt = removed.ReportedAt,
            DecidedBy = removed.RemovedBy,
            DecidedAt = removed.RemovedAt,
            TrainerComment = removed.TrainerReview.Comment,
            TrainingComment = removed.TrainingReview.Comment,
            RowVersion = removed.RowVersion,
            TrainingId = context.TrainingSessions
                .Where(session => session.Id == removed.TrainingSessionId)
                .Select(session => session.TrainingId)
                .FirstOrDefault()
        });

    private async Task<Dictionary<Guid, CommentReportDto>> DescribeAsync(
        IReadOnlyList<Row> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.RemovedId).OfType<RemovedAnswerId>().ToList();
        var searches = ids.Count == 0 ? [] : await context.AuthorSearches.AsNoTracking()
            .Where(search => ids.Contains(search.RemovedAnswerId))
            .OrderByDescending(search => search.RequestedAt).ThenBy(search => search.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var people = await names.FindManyAsync(
            [
                .. rows.Select(row => row.DecidedBy?.Value).OfType<Guid>()
                    .Concat(searches.Select(search => search.RequestedBy.Value))
                    .Distinct()
            ],
            cancellationToken).ConfigureAwait(false);
        var trainings = await titles.FindTitlesAsync(
            [.. rows.Select(row => row.TrainingId?.Value).OfType<Guid>().Distinct()], cancellationToken).ConfigureAwait(false);

        return rows.ToDictionary(row => row.Id, row => new CommentReportDto
        {
            Id = row.Id,
            Subject = row.Subject.Name,
            TrainingTitle = row.TrainingId is { } training ? trainings.GetValueOrDefault(training.Value) : null,
            Comment = (row.IsAboutTheTrainer ? row.TrainerComment : row.TrainingComment) ?? string.Empty,
            OtherComment = row.IsAboutTheTrainer ? row.TrainingComment : row.TrainerComment,
            Ground = row.Ground.Name,
            ReportedAt = row.ReportedAt,
            Status = row.Status.Name,
            DecidedBy = row.DecidedBy is { } decider ? NameOf(decider.Value) : null,
            DecidedAt = row.DecidedAt,
            Searches =
            [
                .. searches.Where(search => search.RemovedAnswerId == row.RemovedId).Select(search => new AuthorSearchDto
                {
                    RequestedBy = NameOf(search.RequestedBy.Value),
                    RequestedAt = search.RequestedAt,
                    Reason = search.Reason.Value
                })
            ],
            RowVersion = row.RowVersion
        });

        string? NameOf(Guid account)
            => people.GetValueOrDefault(account) is { } name ? $"{name.Firstname} {name.Lastname}" : null;
    }

    private sealed class Row
    {
        public CommentReportId? ReportId { get; init; }

        public RemovedAnswerId? RemovedId { get; init; }

        public required ReviewSubject Subject { get; init; }

        public required ReportGround Ground { get; init; }

        public required DateTimeOffset ReportedAt { get; init; }

        public ReportStatus Status { get; init; } = ReportStatus.Removed;

        public UserId? DecidedBy { get; init; }

        public DateTimeOffset? DecidedAt { get; init; }

        public string? TrainerComment { get; init; }

        public string? TrainingComment { get; init; }

        public required byte[] RowVersion { get; init; }

        public TrainingId? TrainingId { get; init; }

        // A removed answer keeps the identifier its report had, so its address never changes.
        public Guid Id => ReportId?.Value ?? RemovedId!.Value;

        public bool IsAboutTheTrainer => Subject == ReviewSubject.Trainer;
    }
}
