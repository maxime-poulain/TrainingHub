using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.CorrectMark;

/// <summary>Validate the target identifiers. Scheduling validates the mark and reason together.</summary>
public sealed class CorrectAttendanceMarkCommandValidator : AbstractValidator<CorrectAttendanceMarkCommand>
{
    /// <summary>Reject empty identifiers.</summary>
    public CorrectAttendanceMarkCommandValidator()
    {
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
