using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.CommentReports;

/// <summary>The body of <c>POST /CommentReport/{commentId}</c>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ReportCommentHttpRequest
{
    /// <summary>Why the comment is reported: <c>Insulting</c> or <c>Discriminatory</c>. A low rating is no reason.</summary>
    [Required]
    public required string Ground { get; init; }
}

/// <summary>What narrows <c>GET /Administration/comment-reports</c>, bound from the query string.</summary>
public sealed class CommentReportFilterHttpRequest
{
    /// <summary>Only the reports in this state, <c>Pending</c>, <c>Kept</c> or <c>Removed</c>, or those that wait when it is absent.</summary>
    [KnownStatus(typeof(ReportStatus))]
    public string? Status { get; init; }
}

/// <summary>The body of <c>POST /Administration/comment-reports/{commentReportId}/decision</c>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class DecideCommentReportHttpRequest
{
    /// <summary><c>Kept</c>, or <c>Removed</c>, which takes the whole answer away and warns whoever wrote it.</summary>
    [Required]
    public required string Decision { get; init; }
}

/// <summary>The body of <c>POST /Administration/comment-reports/{commentReportId}/author-searches</c>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class SearchCommentAuthorHttpRequest
{
    /// <summary>Why the administrator looks for whoever wrote the comment, in at most 500 characters. It is recorded.</summary>
    [Required]
    public required string Reason { get; init; }
}
