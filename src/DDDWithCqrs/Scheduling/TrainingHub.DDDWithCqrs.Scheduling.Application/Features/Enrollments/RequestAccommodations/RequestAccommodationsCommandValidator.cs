using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.RequestAccommodations;

/// <summary>
/// Refuses a <see cref="RequestAccommodationsCommand"/> that names no enrollment. Which needs exist,
/// and that a consent covers them, is the domain's to say.
/// </summary>
public sealed class RequestAccommodationsCommandValidator : AbstractValidator<RequestAccommodationsCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public RequestAccommodationsCommandValidator()
    {
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
