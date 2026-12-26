using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetById;

/// <summary>Refuses a <see cref="GetCommentReportByIdQuery"/> whose identifier is empty.</summary>
public sealed class GetCommentReportByIdQueryValidator : AbstractValidator<GetCommentReportByIdQuery>
{
    /// <summary>Declares the rules.</summary>
    public GetCommentReportByIdQueryValidator()
    {
        RuleFor(query => query.CommentReportId).NotEmpty();
    }
}
