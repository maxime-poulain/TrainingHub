using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.DeleteAccommodations;

/// <summary>
/// Refuses a <see cref="DeleteAccommodationRequestCommand"/> whose identifier is empty.
/// </summary>
public sealed class DeleteAccommodationRequestCommandValidator : AbstractValidator<DeleteAccommodationRequestCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public DeleteAccommodationRequestCommandValidator()
    {
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
