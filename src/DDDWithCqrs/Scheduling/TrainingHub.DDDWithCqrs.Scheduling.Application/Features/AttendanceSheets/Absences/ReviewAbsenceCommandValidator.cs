using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Absences;

/// <summary>Reject empty identifiers before loading the declaration.</summary>
public sealed class ReviewAbsenceCommandValidator : AbstractValidator<ReviewAbsenceCommand>
{
    /// <summary>Validate the route identifiers.</summary>
    public ReviewAbsenceCommandValidator()
    {
        RuleFor(item => item.TrainingSessionId).NotEmpty();
        RuleFor(item => item.TrainingOccurrenceId).NotEmpty();
        RuleFor(item => item.EnrollmentId).NotEmpty();
    }
}
