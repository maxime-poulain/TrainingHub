using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.CorrectTime;

/// <summary>Validate the target identifiers. Scheduling validates the time and reason together.</summary>
public sealed class CorrectAttendanceTimeCommandValidator : AbstractValidator<CorrectAttendanceTimeCommand>
{
    /// <summary>Reject empty identifiers.</summary>
    public CorrectAttendanceTimeCommandValidator()
    {
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
