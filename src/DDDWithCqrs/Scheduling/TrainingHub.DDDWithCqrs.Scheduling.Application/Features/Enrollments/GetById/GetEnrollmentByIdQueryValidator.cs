using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetById;

/// <summary>
/// Refuses a <see cref="GetEnrollmentByIdQuery"/> whose identifier is empty.
/// </summary>
public sealed class GetEnrollmentByIdQueryValidator : AbstractValidator<GetEnrollmentByIdQuery>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public GetEnrollmentByIdQueryValidator()
    {
        RuleFor(query => query.Id).NotEmpty();
    }
}
