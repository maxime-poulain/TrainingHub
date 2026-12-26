using FluentValidation;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetByStatus;

/// <summary>Refuses a <see cref="GetCommentReportsByStatusQuery"/> whose status is unknown.</summary>
public sealed class GetCommentReportsByStatusQueryValidator : AbstractValidator<GetCommentReportsByStatusQuery>
{
    /// <summary>Declares the rules.</summary>
    public GetCommentReportsByStatusQueryValidator()
    {
        RuleFor(query => query.Status)
            .Must(status => string.IsNullOrWhiteSpace(status)
                || ReportStatus.GetStatuses().Any(known => known.Name.Equals(status, StringComparison.Ordinal)))
            .WithMessage("No status of a report answers to that name.");
    }
}
