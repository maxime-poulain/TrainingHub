using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.Decide;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetById;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetByStatus;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetFoundAuthor;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.Report;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.SearchAuthor;
using TrainingHub.Shared.Common.Pagination;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Validators;

/// <summary>A message about a comment names it. Grounds, decisions and reasons are the domain's to judge (ADR 0043, ADR 0046).</summary>
public sealed class CommentReportValidatorTests
{
    /// <summary>Only an empty identifier is refused here, even beside words the domain will refuse.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AMessage_IsValid_WhenItNamesItsComment(bool named)
    {
        var id = named ? Guid.NewGuid() : Guid.Empty;

        new ReportCommentCommandValidator().Validate(new ReportCommentCommand(id, "")).IsValid.Should().Be(named);
        new DecideCommentReportCommandValidator().Validate(new DecideCommentReportCommand(id, "", [])).IsValid.Should().Be(named);
        new SearchCommentAuthorCommandValidator().Validate(new SearchCommentAuthorCommand(id, Guid.NewGuid(), "")).IsValid.Should().Be(named);
        new SearchCommentAuthorCommandValidator().Validate(new SearchCommentAuthorCommand(Guid.NewGuid(), id, "")).IsValid.Should().Be(named);
        new GetCommentReportByIdQueryValidator().Validate(new GetCommentReportByIdQuery(id)).IsValid.Should().Be(named);
        new GetFoundAuthorBySearchQueryValidator().Validate(new GetFoundAuthorBySearchQuery(id, Guid.NewGuid())).IsValid.Should().Be(named);
        new GetFoundAuthorBySearchQueryValidator().Validate(new GetFoundAuthorBySearchQuery(Guid.NewGuid(), id)).IsValid.Should().Be(named);
    }

    /// <summary>A page is asked for one of the three states or for all of them.</summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("Pending", true)]
    [InlineData("Removed", true)]
    [InlineData("pending", false)]
    [InlineData("Deleted", false)]
    public void APage_IsAskedForAKnownStatus(string? status, bool valid)
        => new GetCommentReportsByStatusQueryValidator().Validate(new GetCommentReportsByStatusQuery(status, new PageRequest()))
            .IsValid.Should().Be(valid);
}
