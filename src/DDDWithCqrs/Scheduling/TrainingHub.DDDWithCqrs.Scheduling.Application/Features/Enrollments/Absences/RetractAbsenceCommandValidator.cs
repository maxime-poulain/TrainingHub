using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Absences;

/// <summary>Reject empty identifiers before loading the declaration.</summary>
public sealed class RetractAbsenceCommandValidator : AbstractValidator<RetractAbsenceCommand>
{
    /// <summary>Validate the route identifiers.</summary>
    public RetractAbsenceCommandValidator()
    {
        RuleFor(item => item.TrainingOccurrenceId).NotEmpty();
        RuleFor(item => item.EnrollmentId).NotEmpty();
    }
}
