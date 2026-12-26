using TrainingHub.Shared.Scheduling.Api.Contracts.CommentReports;
using TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

/// <summary>Maps the reports of comments to HTTP.</summary>
public static class CommentReportMappings
{
    /// <summary>Maps one report.</summary>
    public static CommentReportHttpResponse ToHttp(this CommentReportDto report)
    {
        ArgumentNullException.ThrowIfNull(report);

        return new CommentReportHttpResponse
        {
            Id = report.Id,
            Subject = report.Subject,
            TrainingTitle = report.TrainingTitle,
            Comment = report.Comment,
            OtherComment = report.OtherComment,
            Ground = report.Ground,
            ReportedAt = report.ReportedAt,
            Status = report.Status,
            DecidedBy = report.DecidedBy,
            DecidedAt = report.DecidedAt,
            Searches =
            [
                .. report.Searches.Select(search => new AuthorSearchHttpResponse
                {
                    RequestedBy = search.RequestedBy,
                    RequestedAt = search.RequestedAt,
                    Reason = search.Reason
                })
            ]
        };
    }

    /// <summary>Maps the reports of one page.</summary>
    public static List<CommentReportHttpResponse> ToHttp(this IEnumerable<CommentReportDto> reports)
    {
        ArgumentNullException.ThrowIfNull(reports);

        return [.. reports.Select(ToHttp)];
    }

    /// <summary>Maps what a search answers.</summary>
    public static FoundAuthorHttpResponse ToHttp(this FoundAuthorDto found)
    {
        ArgumentNullException.ThrowIfNull(found);

        return new FoundAuthorHttpResponse { MemberId = found.MemberId };
    }
}
