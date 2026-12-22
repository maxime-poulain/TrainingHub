using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Reviews;

/// <summary>Reject empty identifiers.</summary>
public sealed class DecideAttendanceReviewCommandValidator : AbstractValidator<DecideAttendanceReviewCommand>
{
    /// <summary>Validate both route parameters.</summary>
    public DecideAttendanceReviewCommandValidator()
    {
        RuleFor(item => item.EnrollmentId).NotEmpty();
        RuleFor(item => item.TrainingOccurrenceId).NotEmpty();
    }
}
