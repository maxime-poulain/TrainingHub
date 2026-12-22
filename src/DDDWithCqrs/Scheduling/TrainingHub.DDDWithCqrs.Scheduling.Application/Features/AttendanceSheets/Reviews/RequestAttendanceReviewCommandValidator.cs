using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Reviews;

/// <summary>Reject empty identifiers.</summary>
public sealed class RequestAttendanceReviewCommandValidator : AbstractValidator<RequestAttendanceReviewCommand>
{
    /// <summary>Validate both route parameters.</summary>
    public RequestAttendanceReviewCommandValidator()
    {
        RuleFor(item => item.EnrollmentId).NotEmpty();
        RuleFor(item => item.TrainingOccurrenceId).NotEmpty();
    }
}
