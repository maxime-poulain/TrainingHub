using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordTime;

/// <summary>Reject empty identifiers. The sheet checks the time after ownership is known.</summary>
public sealed class RecordAttendanceTimeCommandValidator : AbstractValidator<RecordAttendanceTimeCommand>
{
    /// <summary>Require the session, occurrence and enrollment.</summary>
    public RecordAttendanceTimeCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
