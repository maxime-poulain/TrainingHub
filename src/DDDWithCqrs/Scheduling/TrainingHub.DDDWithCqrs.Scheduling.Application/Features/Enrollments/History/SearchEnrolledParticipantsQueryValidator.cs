using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.History;

/// <summary>Requires both names within the account holder's name limits.</summary>
public sealed class SearchEnrolledParticipantsQueryValidator : AbstractValidator<SearchEnrolledParticipantsQuery>
{
    /// <summary>Defines the name constraints.</summary>
    public SearchEnrolledParticipantsQueryValidator()
    {
        RuleFor(query => query.Firstname).NotEmpty().MaximumLength(50);
        RuleFor(query => query.Lastname).NotEmpty().MaximumLength(50);
    }
}
