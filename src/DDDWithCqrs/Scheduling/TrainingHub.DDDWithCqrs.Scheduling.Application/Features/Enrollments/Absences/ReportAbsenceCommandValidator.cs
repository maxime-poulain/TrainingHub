using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Absences;

/// <summary>Reject empty identifiers before loading the declaration.</summary>
public sealed class ReportAbsenceCommandValidator : AbstractValidator<ReportAbsenceCommand>
{
    /// <summary>Validate the route identifiers.</summary>
    public ReportAbsenceCommandValidator()
    {
        RuleFor(item => item.TrainingOccurrenceId).NotEmpty();
        RuleFor(item => item.EnrollmentId).NotEmpty();
    }
}
